using MainApp.Infrastructure;
using MainApp.Workers.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MainApp.Workers.Options;
using MainApp.Application.Options;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);

// Add Infrastructure dependencies (MongoDB, Redis, API Client, Repositories)
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.Configure<StaticDataWorkerOptions>(builder.Configuration.GetSection("Workers:StaticData"));
builder.Services.Configure<MasterDataWorkerOptions>(builder.Configuration.GetSection("Workers:MasterData"));
builder.Services.Configure<DailyDynamicWorkerOptions>(builder.Configuration.GetSection("Workers:DailyDynamic"));
builder.Services.Configure<RealtimeWorkerOptions>(builder.Configuration.GetSection("Workers:Realtime"));
builder.Services.Configure<HistoricalBackfillWorkerOptions>(builder.Configuration.GetSection("Workers:HistoricalBackfill"));
builder.Services.Configure<WorldCupDigestWorkerOptions>(builder.Configuration.GetSection("Workers:WorldCupDigest"));
builder.Services.Configure<NewsIngestWorkerOptions>(builder.Configuration.GetSection("Workers:NewsIngest"));
builder.Services.Configure<NewsDetailIngestWorkerOptions>(builder.Configuration.GetSection("Workers:NewsDetailIngest"));
builder.Services.Configure<OracleWorkerOptions>(builder.Configuration.GetSection("Workers:Oracle"));
// ViewerActivation disabled — users now active immediately on registration
// builder.Services.Configure<ViewerActivationWorkerOptions>(builder.Configuration.GetSection("Workers:ViewerActivation"));
builder.Services.Configure<WorldCupOptions>(builder.Configuration.GetSection("WorldCup"));
builder.Services.Configure<NewsOptions>(builder.Configuration.GetSection("News"));

builder.Services.AddHostedService<LeagueSeasonWorker>();

builder.Services.AddHostedService<InfrequentDataWorker>();
builder.Services.AddHostedService<MasterDataWorker>();
builder.Services.AddHostedService<DailyDynamicWorker>();
builder.Services.AddHostedService<RealtimeWorker>();
builder.Services.AddHostedService<HistoricalBackfillWorker>();
builder.Services.AddHostedService<WorldCupDigestWorker>();
builder.Services.AddHostedService<NewsIngestWorker>();
builder.Services.AddHostedService<NewsDetailIngestWorker>();
builder.Services.AddHostedService<OracleWorker>();
// ViewerActivation disabled — users now active immediately on registration
// builder.Services.AddHostedService<ViewerActivationWorker>();

var host = builder.Build();
host.Run();
