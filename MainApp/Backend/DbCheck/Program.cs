using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace DbCheck
{
    class Program
    {
        static async Task Main(string[] args)
        {
            var mode = args.Length > 0 ? args[0].Trim() : string.Empty;
            var fixtureId = int.TryParse(mode, out var parsed) ? parsed : 0;

            var mongoUri = Environment.GetEnvironmentVariable("MONGODB_URI");
            if (string.IsNullOrWhiteSpace(mongoUri))
            {
                mongoUri = "mongodb://localhost:27017";
            }

            var dbName = Environment.GetEnvironmentVariable("MONGODB_DB");
            if (string.IsNullOrWhiteSpace(dbName))
            {
                dbName = "MainApp";
            }

            var client = new MongoClient(mongoUri);

            if (string.Equals(mode, "list-dbs", StringComparison.OrdinalIgnoreCase))
            {
                var dbNames = await client.ListDatabaseNames().ToListAsync();
                Console.WriteLine("Available databases:");
                foreach (var name in dbNames)
                {
                    Console.WriteLine($"- {name}");
                    var currentDb = client.GetDatabase(name);
                    var collNames = await currentDb.ListCollectionNames().ToListAsync();
                    Console.WriteLine($"  Collections: {string.Join(", ", collNames)}");
                }
                return;
            }

            var db = client.GetDatabase(dbName);

            var matchDetails = db.GetCollection<BsonDocument>("match_details");
            var fixtures = db.GetCollection<BsonDocument>("fixtures");
            var syncTracking = db.GetCollection<BsonDocument>("sync_tracking");
            var matchH2H = db.GetCollection<BsonDocument>("match_h2h");
            var leagueSeasons = db.GetCollection<BsonDocument>("league_seasons");
            var leagues = db.GetCollection<BsonDocument>("leagues");
            var workerErrorLogs = db.GetCollection<BsonDocument>("worker_error_logs");

            if (string.Equals(mode, "sync", StringComparison.OrdinalIgnoreCase))
            {
                await DumpSyncTrackingSummaryAsync(fixtures, matchDetails, syncTracking);
                await DumpLeagueSeasonSummaryAsync(leagueSeasons, leagues);
                return;
            }

            if (string.Equals(mode, "reset-failed", StringComparison.OrdinalIgnoreCase))
            {
                await ResetFailedLeagueSeasonsAsync(leagueSeasons);
                return;
            }

            if (string.Equals(mode, "check-logs", StringComparison.OrdinalIgnoreCase))
            {
                await CheckWorkerErrorLogsAsync(workerErrorLogs);
                return;
            }

            if (string.Equals(mode, "h2h", StringComparison.OrdinalIgnoreCase))
            {
                var team1 = args.Length > 1 && int.TryParse(args[1], out var t1) ? t1 : 0;
                var team2 = args.Length > 2 && int.TryParse(args[2], out var t2) ? t2 : 0;
                if (team1 == 0 || team2 == 0)
                {
                    Console.WriteLine("Usage: h2h <team1Id> <team2Id>");
                    return;
                }

                var a = Math.Min(team1, team2);
                var b = Math.Max(team1, team2);
                var h2hId = $"{a}-{b}";

                var cached = await matchH2H.Find(Builders<BsonDocument>.Filter.Eq("_id", h2hId)).FirstOrDefaultAsync();
                if (cached == null)
                {
                    Console.WriteLine($"match_h2h not found for id={h2hId}");
                }
                else
                {
                    var fixturesCount = cached.TryGetValue("Fixtures", out var fx) && fx.IsBsonArray ? fx.AsBsonArray.Count : 0;
                    Console.WriteLine($"match_h2h found: id={h2hId}, fixtures={fixturesCount}");
                }

                var forward = Builders<BsonDocument>.Filter.Eq("HomeTeamId", team1) & Builders<BsonDocument>.Filter.Eq("AwayTeamId", team2);
                var reverse = Builders<BsonDocument>.Filter.Eq("HomeTeamId", team2) & Builders<BsonDocument>.Filter.Eq("AwayTeamId", team1);
                var finished = Builders<BsonDocument>.Filter.In("Status", new[] { "FT", "AET", "PEN" });
                var filter = (forward | reverse) & finished;

                var count = await fixtures.CountDocumentsAsync(filter);
                var h2hSample = await fixtures.Find(filter)
                    .Project(new BsonDocument { { "_id", 1 }, { "Date", 1 }, { "Status", 1 }, { "HomeScore", 1 }, { "AwayScore", 1 } })
                    .Sort(Builders<BsonDocument>.Sort.Descending("Date"))
                    .Limit(5)
                    .ToListAsync();

                Console.WriteLine($"fixtures h2h in DB: team1={team1}, team2={team2}, finishedCount={count}, sampleCount={h2hSample.Count}");
                foreach (var s in h2hSample)
                {
                    Console.WriteLine(s.ToJson());
                }

                return;
            }

            if (fixtureId > 0)
            {
                var fixtureDoc = await fixtures.Find(Builders<BsonDocument>.Filter.Eq("_id", fixtureId))
                    .Project(new BsonDocument
                    {
                        { "_id", 1 },
                        { "LeagueId", 1 },
                        { "Season", 1 },
                        { "Status", 1 },
                        { "Date", 1 },
                        { "HomeTeamName", 1 },
                        { "AwayTeamName", 1 }
                    })
                    .FirstOrDefaultAsync();

                if (fixtureDoc == null)
                {
                    Console.WriteLine($"fixture not found for fixtureId={fixtureId}");
                }
                else
                {
                    var leagueId = fixtureDoc.TryGetValue("LeagueId", out var l) && l.IsInt32 ? l.AsInt32 : 0;
                    var season = fixtureDoc.TryGetValue("Season", out var s) && s.IsInt32 ? s.AsInt32 : 0;
                    var status = fixtureDoc.TryGetValue("Status", out var st) ? st.ToString() : string.Empty;
                    Console.WriteLine($"fixture: fixtureId={fixtureId}, leagueId={leagueId}, season={season}, status={status}");

                    if (leagueId > 0 && season > 0)
                    {
                        var trackingFilter = Builders<BsonDocument>.Filter.Eq("DataType", "MatchDetails")
                                           & Builders<BsonDocument>.Filter.Eq("LeagueId", leagueId)
                                           & Builders<BsonDocument>.Filter.Eq("Season", season);
                        var tracking = await syncTracking.Find(trackingFilter).FirstOrDefaultAsync();
                        if (tracking == null)
                        {
                            Console.WriteLine($"sync_tracking: MatchDetails leagueId={leagueId} season={season} not found");
                        }
                        else
                        {
                            var isCompleted = tracking.TryGetValue("IsCompleted", out var c) && c.IsBoolean ? c.AsBoolean : false;
                            var lastSync = tracking.TryGetValue("LastSyncAt", out var t) ? t.ToString() : string.Empty;
                            Console.WriteLine($"sync_tracking: MatchDetails leagueId={leagueId} season={season}, isCompleted={isCompleted}, lastSyncAt={lastSync}");
                        }
                    }
                }

                var byId = await matchDetails.Find(Builders<BsonDocument>.Filter.Eq("_id", fixtureId)).FirstOrDefaultAsync();
                if (byId == null)
                {
                    Console.WriteLine($"match_details not found for fixtureId={fixtureId}");
                }
                else
                {
                    DumpDetailsSummary($"match_details for fixtureId={fixtureId}", byId);
                }

                var apiKey = ResolveApiFootballKey();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    var api = new HttpClient { BaseAddress = new Uri("https://v3.football.api-sports.io/") };
                    api.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", apiKey);

                    var eventsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/events?fixture={fixtureId}");
                    var lineupsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/lineups?fixture={fixtureId}");
                    var statsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/statistics?fixture={fixtureId}");

                    Console.WriteLine($"api-football: fixtureId={fixtureId}, events={eventsCount}, lineups={lineupsCount}, statistics={statsCount}");
                }
                else
                {
                    Console.WriteLine("api-football: missing ApiKey (set API_FOOTBALL_KEY env or Workers/appsettings.json).");
                }
            }
            else
            {
                await DumpMatchDetailsTrackingReportAsync(fixtures, matchDetails, syncTracking);
            }

            var substantialFilter = Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Exists("Events.0"),
                Builders<BsonDocument>.Filter.Exists("Statistics.0"),
                Builders<BsonDocument>.Filter.Exists("Lineups.Home.StartingXI.0"),
                Builders<BsonDocument>.Filter.Exists("Lineups.Away.StartingXI.0"),
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Home"),
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Away")
            );

            var sample = await matchDetails.Find(substantialFilter).Sort(Builders<BsonDocument>.Sort.Descending("_id")).FirstOrDefaultAsync();
            if (sample == null)
            {
                Console.WriteLine("No substantial match_details found.");
                return;
            }

            DumpDetailsSummary("sample substantial match_details", sample);

            var sampleWithEvents = await matchDetails
                .Find(Builders<BsonDocument>.Filter.Exists("Events.0"))
                .Sort(Builders<BsonDocument>.Sort.Descending("_id"))
                .FirstOrDefaultAsync();
            if (sampleWithEvents != null)
            {
                DumpDetailsSummary("sample match_details with Events", sampleWithEvents);

                var apiKey = ResolveApiFootballKey();
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    var api = new HttpClient { BaseAddress = new Uri("https://v3.football.api-sports.io/") };
                    api.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", apiKey);

                    var sampleId = sampleWithEvents.TryGetValue("_id", out var idVal) && idVal.IsInt32 ? idVal.AsInt32 : 0;
                    if (sampleId > 0)
                    {
                        var eventsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/events?fixture={sampleId}");
                        var lineupsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/lineups?fixture={sampleId}");
                        var statsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/statistics?fixture={sampleId}");
                        Console.WriteLine($"api-football (sample with Events): fixtureId={sampleId}, events={eventsCount}, lineups={lineupsCount}, statistics={statsCount}");
                    }
                }
            }

            var total = await matchDetails.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty);
            var withEvents = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.Exists("Events.0"));
            var withStats = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.Exists("Statistics.0"));
            var withHomeXi = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.Exists("Lineups.Home.StartingXI.0"));
            var withAwayXi = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.Exists("Lineups.Away.StartingXI.0"));
            var withFulltime = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Home"),
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Away")
            ));
            var empty = await matchDetails.CountDocumentsAsync(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Not(Builders<BsonDocument>.Filter.Exists("Events.0")),
                Builders<BsonDocument>.Filter.Not(Builders<BsonDocument>.Filter.Exists("Statistics.0")),
                Builders<BsonDocument>.Filter.Not(Builders<BsonDocument>.Filter.Exists("Lineups.Home.StartingXI.0")),
                Builders<BsonDocument>.Filter.Not(Builders<BsonDocument>.Filter.Exists("Lineups.Away.StartingXI.0")),
                Builders<BsonDocument>.Filter.Not(Builders<BsonDocument>.Filter.Or(
                    Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Home"),
                    Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Away")
                ))
            ));

            Console.WriteLine($"match_details counts: total={total}, withEvents={withEvents}, withStatistics={withStats}, withHomeXI={withHomeXi}, withAwayXI={withAwayXi}, withFulltimeScore={withFulltime}, empty={empty}");
        }

        private static async Task DumpSyncTrackingSummaryAsync(
            IMongoCollection<BsonDocument> fixtures,
            IMongoCollection<BsonDocument> matchDetails,
            IMongoCollection<BsonDocument> syncTracking)
        {
            var docs = await syncTracking.Find(FilterDefinition<BsonDocument>.Empty)
                .Project(new BsonDocument
                {
                    { "DataType", 1 },
                    { "LeagueId", 1 },
                    { "Season", 1 },
                    { "IsCompleted", 1 },
                    { "LastSyncAt", 1 }
                })
                .Sort(Builders<BsonDocument>.Sort.Descending("LastSyncAt"))
                .Limit(500)
                .ToListAsync();

            if (docs.Count == 0)
            {
                Console.WriteLine("sync_tracking: empty");
                return;
            }

            Console.WriteLine($"sync_tracking: totalDocs(sampled)={docs.Count}");

            var byType = docs
                .GroupBy(d => d.TryGetValue("DataType", out var t) ? t.AsString : "Unknown")
                .OrderBy(g => g.Key);

            foreach (var g in byType)
            {
                var completed = g.Count(d => d.TryGetValue("IsCompleted", out var c) && c.IsBoolean && c.AsBoolean);
                var incomplete = g.Count() - completed;
                var latest = g.FirstOrDefault();
                var latestAt = latest?.TryGetValue("LastSyncAt", out var lt) == true ? lt.ToString() : "";
                var latestIncomplete = g.FirstOrDefault(d => !(d.TryGetValue("IsCompleted", out var c) && c.IsBoolean && c.AsBoolean));
                var liLeague = latestIncomplete?.TryGetValue("LeagueId", out var liL) == true && liL.IsInt32 ? liL.AsInt32 : 0;
                var liSeason = latestIncomplete?.TryGetValue("Season", out var liS) == true && liS.IsInt32 ? liS.AsInt32 : 0;
                var liAt = latestIncomplete?.TryGetValue("LastSyncAt", out var liT) == true ? liT.ToString() : "";
                var liSuffix = latestIncomplete != null ? $", latestIncomplete={liLeague}_{liSeason} at {liAt}" : "";
                Console.WriteLine($"- {g.Key}: completed={completed}, incomplete={incomplete}, latestLastSyncAt={latestAt}{liSuffix}");
            }

            var latestIncompleteMatchDetails = docs
                .Where(d => d.TryGetValue("DataType", out var t) && t.AsString == "MatchDetails")
                .Where(d => !(d.TryGetValue("IsCompleted", out var c) && c.IsBoolean && c.AsBoolean))
                .FirstOrDefault();

            if (latestIncompleteMatchDetails == null)
            {
                Console.WriteLine("match_details tracking: no incomplete season found");
                return;
            }

            var leagueId = latestIncompleteMatchDetails.TryGetValue("LeagueId", out var l) && l.IsInt32 ? l.AsInt32 : 0;
            var season = latestIncompleteMatchDetails.TryGetValue("Season", out var s) && s.IsInt32 ? s.AsInt32 : 0;
            var lastSyncAt = latestIncompleteMatchDetails.TryGetValue("LastSyncAt", out var ls) ? ls.ToString() : "";

            var finishedFilter = Builders<BsonDocument>.Filter.Eq("LeagueId", leagueId)
                               & Builders<BsonDocument>.Filter.Eq("Season", season)
                               & Builders<BsonDocument>.Filter.In("Status", new[] { "FT", "AET", "PEN" });

            var fixtureIds = await fixtures.Find(finishedFilter)
                .Project(new BsonDocument { { "_id", 1 } })
                .ToListAsync();

            var ids = fixtureIds
                .Select(x => x.TryGetValue("_id", out var idVal) && idVal.IsInt32 ? idVal.AsInt32 : 0)
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            var substantialFilter = Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Exists("Events.0"),
                Builders<BsonDocument>.Filter.Exists("Statistics.0"),
                Builders<BsonDocument>.Filter.Exists("Lineups.Home.StartingXI.0"),
                Builders<BsonDocument>.Filter.Exists("Lineups.Away.StartingXI.0"),
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Home"),
                Builders<BsonDocument>.Filter.Exists("Score.Fulltime.Away")
            );

            var inIds = Builders<BsonDocument>.Filter.In("_id", ids);
            var substantialCount = ids.Count == 0
                ? 0
                : (int)await matchDetails.CountDocumentsAsync(inIds & substantialFilter);

            var finishedCount = ids.Count;
            var missing = Math.Max(0, finishedCount - substantialCount);

            Console.WriteLine($"match_details latest incomplete: leagueId={leagueId}, season={season}, lastSyncAt={lastSyncAt}, finishedFixtures={finishedCount}, substantialDetails={substantialCount}, missing={missing}");
        }

        private static void DumpDetailsSummary(string label, BsonDocument doc)
        {
            int fixtureId = doc.TryGetValue("_id", out var idVal) && idVal.IsInt32 ? idVal.AsInt32 : 0;

            var eventsCount = doc.TryGetValue("Events", out var eventsVal) && eventsVal.IsBsonArray ? eventsVal.AsBsonArray.Count : 0;
            var statsCount = doc.TryGetValue("Statistics", out var statsVal) && statsVal.IsBsonArray ? statsVal.AsBsonArray.Count : 0;

            var homeXi = 0;
            var awayXi = 0;
            if (doc.TryGetValue("Lineups", out var lineupsVal) && lineupsVal.IsBsonDocument)
            {
                var lineups = lineupsVal.AsBsonDocument;
                homeXi = TryGetArrayCount(lineups, "Home", "StartingXI");
                awayXi = TryGetArrayCount(lineups, "Away", "StartingXI");
            }

            int? fullHome = null;
            int? fullAway = null;
            if (doc.TryGetValue("Score", out var scoreVal) && scoreVal.IsBsonDocument)
            {
                var score = scoreVal.AsBsonDocument;
                if (score.TryGetValue("Fulltime", out var fulltimeVal) && fulltimeVal.IsBsonDocument)
                {
                    var fulltime = fulltimeVal.AsBsonDocument;
                    fullHome = TryGetNullableInt(fulltime, "Home");
                    fullAway = TryGetNullableInt(fulltime, "Away");
                }
            }

            Console.WriteLine($"{label}: fixtureId={fixtureId}, events={eventsCount}, statistics={statsCount}, homeXI={homeXi}, awayXI={awayXi}, fulltime={fullHome?.ToString() ?? "null"}-{fullAway?.ToString() ?? "null"}");
        }

        private static int TryGetArrayCount(BsonDocument root, string docKey, string arrayKey)
        {
            if (!root.TryGetValue(docKey, out var nestedVal) || !nestedVal.IsBsonDocument) return 0;
            var nested = nestedVal.AsBsonDocument;
            if (!nested.TryGetValue(arrayKey, out var arrVal) || !arrVal.IsBsonArray) return 0;
            return arrVal.AsBsonArray.Count;
        }

        private static int? TryGetNullableInt(BsonDocument root, string key)
        {
            if (!root.TryGetValue(key, out var val) || val.IsBsonNull) return null;
            return val.IsInt32 ? val.AsInt32 : null;
        }

        private static string ResolveApiFootballKey()
        {
            var fromEnv = Environment.GetEnvironmentVariable("API_FOOTBALL_KEY");
            if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();

            var baseDir = AppContext.BaseDirectory;
            var appsettingsPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "Workers", "appsettings.json"));
            if (!File.Exists(appsettingsPath)) return string.Empty;

            try
            {
                var json = File.ReadAllText(appsettingsPath);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("ApiFootball", out var apiFootball)) return string.Empty;
                if (!apiFootball.TryGetProperty("ApiKey", out var apiKey)) return string.Empty;
                return apiKey.GetString() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static async Task<int?> GetApiFootballResponseCountAsync(HttpClient http, string relativeUrl)
        {
            try
            {
                using var resp = await http.GetAsync(relativeUrl);
                if (!resp.IsSuccessStatusCode)
                {
                    Console.WriteLine($"api-football http {(int)resp.StatusCode} for {relativeUrl}");
                    return null;
                }

                var raw = await resp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Array)
                {
                    return 0;
                }

                return response.GetArrayLength();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"api-football error for {relativeUrl}: {ex.Message}");
                return null;
            }
        }

        private static async Task ResetFailedLeagueSeasonsAsync(IMongoCollection<BsonDocument> leagueSeasons)
        {
            Console.WriteLine("Resetting failed league-seasons to 'not_yet'...");

            var filter = Builders<BsonDocument>.Filter.Eq("Status", "failed");
            var update = Builders<BsonDocument>.Update
                .Set("Status", "not_yet")
                .Unset("Error")
                .Unset("LastErrorAt");

            var result = await leagueSeasons.UpdateManyAsync(filter, update);
            Console.WriteLine($"Reset {result.ModifiedCount} league-seasons!");
        }

        private static async Task DumpLeagueSeasonSummaryAsync(
            IMongoCollection<BsonDocument> leagueSeasons,
            IMongoCollection<BsonDocument> leagues)
        {
            Console.WriteLine("\n--- League Season Crawl Status ---");

            var allLeagueSeasons = await leagueSeasons.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            if (allLeagueSeasons.Count == 0)
            {
                Console.WriteLine("league_seasons: empty");
                return;
            }

            var leagueLookup = new Dictionary<int, BsonDocument>();
            var allLeagues = await leagues.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            foreach (var l in allLeagues)
            {
                var id = l.TryGetValue("_id", out var idVal) && idVal.IsInt32 ? idVal.AsInt32 : 0;
                if (id > 0) leagueLookup[id] = l;
            }

            var grouped = allLeagueSeasons
                .GroupBy(ls => ls.TryGetValue("Status", out var s) ? s.AsString : "unknown")
                .OrderBy(g => g.Key);

            foreach (var g in grouped)
            {
                Console.WriteLine($"- {g.Key}: {g.Count()} entries");
            }

            Console.WriteLine("\n--- Not Yet Crawled (not_yet) ---");
            var notYet = allLeagueSeasons
                .Where(ls => ls.TryGetValue("Status", out var s) && s.AsString == "not_yet")
                .OrderBy(ls => ls.TryGetValue("Tier", out var t) && t.IsInt32 ? t.AsInt32 : 999)
                .ThenBy(ls => ls.TryGetValue("LeagueId", out var lid) && lid.IsInt32 ? lid.AsInt32 : 0)
                .ThenBy(ls => ls.TryGetValue("Season", out var ssn) && ssn.IsInt32 ? ssn.AsInt32 : 0)
                .Take(50);

            foreach (var ls in notYet)
            {
                var leagueId = ls.TryGetValue("LeagueId", out var lid) && lid.IsInt32 ? lid.AsInt32 : 0;
                var season = ls.TryGetValue("Season", out var ssn) && ssn.IsInt32 ? ssn.AsInt32 : 0;
                var tier = ls.TryGetValue("Tier", out var t) && t.IsInt32 ? t.AsInt32 : 3;
                var leagueName = leagueLookup.TryGetValue(leagueId, out var leagueDoc)
                    ? (leagueDoc.TryGetValue("Name", out var n) ? n.AsString : "Unknown League")
                    : "Unknown League";
                Console.WriteLine($"  Tier {tier}: League {leagueId} ({leagueName}) - Season {season}");
            }

            Console.WriteLine("\n--- In Progress (in_progress) ---");
            var inProgress = allLeagueSeasons
                .Where(ls => ls.TryGetValue("Status", out var s) && s.AsString == "in_progress")
                .OrderBy(ls => ls.TryGetValue("StartedAt", out var d) ? d.ToString() : string.Empty);

            foreach (var ls in inProgress)
            {
                var leagueId = ls.TryGetValue("LeagueId", out var lid) && lid.IsInt32 ? lid.AsInt32 : 0;
                var season = ls.TryGetValue("Season", out var ssn) && ssn.IsInt32 ? ssn.AsInt32 : 0;
                var startedAt = ls.TryGetValue("StartedAt", out var d) ? d.ToString() : "N/A";
                var leagueName = leagueLookup.TryGetValue(leagueId, out var leagueDoc)
                    ? (leagueDoc.TryGetValue("Name", out var n) ? n.AsString : "Unknown League")
                    : "Unknown League";
                Console.WriteLine($"  League {leagueId} ({leagueName}) - Season {season} (started: {startedAt})");
            }

            Console.WriteLine("\n--- Failed (failed) ---");
            var failed = allLeagueSeasons
                .Where(ls => ls.TryGetValue("Status", out var s) && s.AsString == "failed")
                .OrderByDescending(ls => ls.TryGetValue("LastErrorAt", out var d) ? d.ToString() : string.Empty)
                .Take(50);

            foreach (var ls in failed)
            {
                var leagueId = ls.TryGetValue("LeagueId", out var lid) && lid.IsInt32 ? lid.AsInt32 : 0;
                var season = ls.TryGetValue("Season", out var ssn) && ssn.IsInt32 ? ssn.AsInt32 : 0;
                var tier = ls.TryGetValue("Tier", out var t) && t.IsInt32 ? t.AsInt32 : 3;
                var lastErrorAt = ls.TryGetValue("LastErrorAt", out var d) ? d.ToString() : "N/A";
                var error = ls.TryGetValue("Error", out var e) ? e.AsString : "N/A";
                var leagueName = leagueLookup.TryGetValue(leagueId, out var leagueDoc)
                    ? (leagueDoc.TryGetValue("Name", out var n) ? n.AsString : "Unknown League")
                    : "Unknown League";
                Console.WriteLine($"  Tier {tier}: League {leagueId} ({leagueName}) - Season {season}");
                Console.WriteLine($"    Last Error: {lastErrorAt}");
                Console.WriteLine($"    Error: {error}");
                Console.WriteLine();
            }
        }

        private static async Task DumpMatchDetailsTrackingReportAsync(
            IMongoCollection<BsonDocument> fixtures,
            IMongoCollection<BsonDocument> matchDetails,
            IMongoCollection<BsonDocument> syncTracking)
        {
            var trackingFilter = Builders<BsonDocument>.Filter.Eq("DataType", "MatchDetails");
            var allTracking = await syncTracking.Find(trackingFilter).ToListAsync();

            var completed = allTracking.Count(t => t.TryGetValue("IsCompleted", out var c) && c.IsBoolean && c.AsBoolean);
            var incomplete = allTracking.Count - completed;

            Console.WriteLine($"sync_tracking MatchDetails: total={allTracking.Count}, completed={completed}, incomplete={incomplete}");

            var incompleteList = allTracking
                .Where(t => !(t.TryGetValue("IsCompleted", out var c) && c.IsBoolean && c.AsBoolean))
                .OrderByDescending(t => t.TryGetValue("LastSyncAt", out var d) ? d.ToString() : string.Empty)
                .Take(12)
                .ToList();

            var apiProbeBudget = 3;
            foreach (var t in incompleteList)
            {
                var leagueId = t.TryGetValue("LeagueId", out var l) && l.IsInt32 ? l.AsInt32 : 0;
                var season = t.TryGetValue("Season", out var s) && s.IsInt32 ? s.AsInt32 : 0;
                var lastSync = t.TryGetValue("LastSyncAt", out var d) ? d.ToString() : string.Empty;
                Console.WriteLine($"incomplete: leagueId={leagueId}, season={season}, lastSyncAt={lastSync}");

                if (leagueId <= 0 || season <= 0) continue;

                var finishedFilter = Builders<BsonDocument>.Filter.Eq("LeagueId", leagueId)
                                   & Builders<BsonDocument>.Filter.Eq("Season", season)
                                   & Builders<BsonDocument>.Filter.In("Status", new[] { "FT", "AET", "PEN" });

                var finishedTotal = await fixtures.CountDocumentsAsync(finishedFilter);

                var recentFinishedDocs = await fixtures.Find(finishedFilter)
                    .Project(new BsonDocument { { "_id", 1 }, { "Date", 1 } })
                    .Sort(Builders<BsonDocument>.Sort.Descending("Date"))
                    .Limit(50)
                    .ToListAsync();

                var recentIds = recentFinishedDocs
                    .Select(x => x.TryGetValue("_id", out var idVal) && idVal.IsInt32 ? (int?)idVal.AsInt32 : null)
                    .Where(x => x.HasValue)
                    .Select(x => x!.Value)
                    .ToList();

                var existingRecent = 0;
                if (recentIds.Count > 0)
                {
                    var mdFilter = Builders<BsonDocument>.Filter.In("_id", recentIds);
                    var existingIds = await matchDetails.Find(mdFilter).Project(new BsonDocument { { "_id", 1 } }).ToListAsync();
                    existingRecent = existingIds.Count;
                }

                Console.WriteLine($"coverage: finishedTotal={finishedTotal}, recent50WithMatchDetails={existingRecent}/{recentIds.Count}");

                if (recentIds.Count > 0 && existingRecent == 0 && apiProbeBudget > 0)
                {
                    apiProbeBudget--;
                    var probeId = recentIds[0];
                    var apiKey = ResolveApiFootballKey();
                    if (!string.IsNullOrWhiteSpace(apiKey))
                    {
                        var api = new HttpClient { BaseAddress = new Uri("https://v3.football.api-sports.io/") };
                        api.DefaultRequestHeaders.TryAddWithoutValidation("x-apisports-key", apiKey);

                        var eventsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/events?fixture={probeId}");
                        var lineupsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/lineups?fixture={probeId}");
                        var statsCount = await GetApiFootballResponseCountAsync(api, $"fixtures/statistics?fixture={probeId}");
                        Console.WriteLine($"api-football probe: fixtureId={probeId}, events={eventsCount}, lineups={lineupsCount}, statistics={statsCount}");
                    }
                }
            }
        }

        private static async Task CheckWorkerErrorLogsAsync(IMongoCollection<BsonDocument> workerErrorLogs)
        {
            Console.WriteLine("\n--- LeagueSeasonWorker Fixtures/Standings Errors (last 20 entries) ---");
            var filter = Builders<BsonDocument>.Filter.Eq("WorkerName", "LeagueSeasonWorker")
                & Builders<BsonDocument>.Filter.Or(
                    Builders<BsonDocument>.Filter.Regex("StepName", new BsonRegularExpression("Fixtures")),
                    Builders<BsonDocument>.Filter.Regex("StepName", new BsonRegularExpression("Standings"))
                );
            
            var logs = await workerErrorLogs.Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Descending("CreatedAt"))
                .Limit(20)
                .ToListAsync();

            foreach (var log in logs)
            {
                Console.WriteLine($"\n📅 {log.GetValue("CreatedAt", "N/A")}");
                Console.WriteLine($"👷 Worker: {log.GetValue("WorkerName", "N/A")}");
                Console.WriteLine($"📊 Step: {log.GetValue("StepName", "N/A")}");
                Console.WriteLine($"🔗 L={log.GetValue("LeagueId", 0)} S={log.GetValue("Season", 0)}");
                Console.WriteLine($"❌ Error: {log.GetValue("Message", "N/A")}");
                var stack = log.GetValue("StackTrace", BsonNull.Value);
                if (!stack.IsBsonNull)
                {
                    Console.WriteLine($"📍 StackTrace (first 800 chars): {stack.AsString.Substring(0, Math.Min(800, stack.AsString.Length))}...");
                }
            }
            Console.WriteLine($"\nTotal LeagueSeasonWorker Fixtures/Standings errors: {await workerErrorLogs.CountDocumentsAsync(filter)}");
            Console.WriteLine($"\nTotal error logs overall: {await workerErrorLogs.CountDocumentsAsync(Builders<BsonDocument>.Filter.Empty)}");
        }
    }
}
