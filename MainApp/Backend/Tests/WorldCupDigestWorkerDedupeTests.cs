using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MainApp.Application.Interfaces;
using MainApp.Domain.Entities;
using MainApp.Workers.Jobs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MainApp.Tests;

[TestClass]
public sealed class WorldCupDigestWorkerDedupeTests
{
    [TestMethod]
    public async Task UpsertIfChangedAsync_IsIdempotent_AndPreservesCreatedAt()
    {
        var repo = new DigestRepoSpy();
        var id = "wc:test";

        var first = new WorldCupDigestItem
        {
            Id = id,
            LeagueId = 1,
            Season = 2026,
            Type = "Status",
            Title = "A",
            Summary = "S",
            EventTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            FixtureId = 1
        };

        await WorldCupDigestWorker.UpsertIfChangedAsync(repo, first);

        Assert.AreEqual(1, repo.UpsertCalls);
        Assert.IsTrue(repo.Items.TryGetValue(id, out var stored1));
        Assert.AreNotEqual(default, stored1.CreatedAt);
        Assert.AreEqual(stored1.CreatedAt, stored1.UpdatedAt);

        var same = new WorldCupDigestItem
        {
            Id = id,
            LeagueId = 1,
            Season = 2026,
            Type = "Status",
            Title = "A",
            Summary = "S",
            EventTime = first.EventTime,
            FixtureId = 1
        };

        await WorldCupDigestWorker.UpsertIfChangedAsync(repo, same);

        Assert.AreEqual(1, repo.UpsertCalls);

        var changed = new WorldCupDigestItem
        {
            Id = id,
            LeagueId = 1,
            Season = 2026,
            Type = "Status",
            Title = "A",
            Summary = "S2",
            EventTime = first.EventTime,
            FixtureId = 1
        };

        await WorldCupDigestWorker.UpsertIfChangedAsync(repo, changed);

        Assert.AreEqual(2, repo.UpsertCalls);
        Assert.IsTrue(repo.Items.TryGetValue(id, out var stored2));
        Assert.AreEqual(stored1.CreatedAt, stored2.CreatedAt);
        Assert.IsTrue(stored2.UpdatedAt >= stored2.CreatedAt);
        Assert.AreEqual("S2", stored2.Summary);
    }

    private sealed class DigestRepoSpy : IWorldCupDigestItemRepository
    {
        public Dictionary<string, WorldCupDigestItem> Items { get; } = new(StringComparer.Ordinal);
        public int UpsertCalls { get; private set; }

        public Task<WorldCupDigestItem?> GetByIdAsync(string id)
        {
            Items.TryGetValue(id, out var item);
            return Task.FromResult<WorldCupDigestItem?>(item);
        }

        public Task UpsertAsync(WorldCupDigestItem item)
        {
            UpsertCalls++;
            Items[item.Id] = item;
            return Task.CompletedTask;
        }

        public Task<IEnumerable<WorldCupDigestItem>> GetLatestAsync(int leagueId, int season, int limit, DateTime? before = null) =>
            Task.FromResult<IEnumerable<WorldCupDigestItem>>(Array.Empty<WorldCupDigestItem>());

        public Task<long> DeleteOlderThanAsync(int leagueId, int season, DateTime cutoffUtc) => Task.FromResult(0L);
    }
}
