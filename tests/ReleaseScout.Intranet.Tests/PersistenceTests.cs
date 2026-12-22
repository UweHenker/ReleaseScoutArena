using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ReleaseScout.Core;

namespace ReleaseScout.Intranet.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly ScoutServer server = new();

    public void Dispose() => server.Dispose();

    [Fact]
    public async Task Neustart_Sicherung_und_Wiederherstellung_erhalten_alle_Beziehungen()
    {
        var package = ScoutServer.Package();
        await Submit(package);
        using (var db = server.Db())
        {
            var report = db.Reports.Single();
            db.Points.Add(new()
            {
                OperationId = Guid.NewGuid(),
                ParticipantId = report.ParticipantId,
                CreatedById = db.Participants.Single(p => p.DisplayName == "Quinn").Id,
                ProductId = "SCOUT-TESTAPP",
                Quarter = report.Quarter,
                ReportId = report.Id,
                Points = 10,
                Reason = "Bestätigt",
                CreatedAtUtc = DateTime.UtcNow,
            });
            db.SaveChanges();
        }

        server.Stop();
        await AssertComplete();

        // Sicherung bei laufendem Dienst.
        var backup = server.PathFor("sicherung.db");
        server.Admin("backup", backup);
        Assert.NotEqual(0, server.TryAdmin("backup", backup).Code);

        await Submit(ScoutServer.Package());
        Assert.Contains("beenden", server.TryAdmin("restore", backup).Output);
        using (var db = server.Db())
            Assert.Equal(2, db.Reports.Count());

        server.Stop();
        Assert.Contains("Bisheriger Stand", server.Admin("restore", backup));
        await AssertComplete();

        async Task AssertComplete()
        {
            var image = await server.Client(ScoutServer.Qa)
                .GetByteArrayAsync($"/api/reports/{package.SubmissionId}/images/{package.Steps[0].Id}");
            Assert.Equal(ScoutServer.Png, image);
            using var db = server.Db();
            var point = db.Points.Include(p => p.Participant).Include(p => p.Report!.Entries).Include(p => p.CreatedBy).Single();
            Assert.Equal(("Alice", "Quinn", 10), (point.Participant!.DisplayName, point.CreatedBy!.DisplayName, point.Points));
            Assert.Equal(package.Steps.Select(s => s.Id).Order(), point.Report!.Entries.Select(e => e.Id).Order());
            Assert.Equal(3, db.Participants.Count());
            Assert.Single(db.Reports);
        }
    }

    [Fact]
    public async Task Aktualisierung_aus_0_2_ordnet_bestehende_Meldungen_ein()
    {
        var package = ScoutServer.Package();
        await Submit(package);
        server.Stop();
        using (var db = server.Db())
        {
            // Zurück auf das Schema von 0.2.0, mit Eingang im dritten Quartal.
            db.Database.ExecuteSqlRaw("UPDATE Reports SET ReceivedAtUtc = '2026-08-15 10:00:00'");
            db.GetService<IMigrator>().Migrate("Initial");
        }

        var list = await server.Client(ScoutServer.Qa).GetStringAsync("/?quarter=20263&status=Open");
        Assert.Contains(package.Title, list);
        var image = await server.Client(ScoutServer.Qa).GetByteArrayAsync($"/api/reports/{package.SubmissionId}/images/{package.Steps[0].Id}");
        Assert.Equal(ScoutServer.Png, image);
    }

    [Fact]
    public void Wiederherstellung_lehnt_fremde_Dateien_ab()
    {
        var file = server.PathFor("fremd.db");
        File.WriteAllText(file, "keine Datenbank, aber lang genug, um nicht als leer zu gelten");

        Assert.Equal(1, server.TryAdmin("restore", file).Code);
        using var db = server.Db();
        Assert.Equal(3, db.Participants.Count());
    }

    [Fact]
    public void Verwaltungsbefehle_pruefen_ihre_Eingaben()
    {
        Assert.Equal(1, server.TryAdmin("participant", "set", "X", "chef", "X").Code);
        Assert.Equal(1, server.TryAdmin("participant", "set", "X", "1", "X").Code);
        Assert.Equal(1, server.TryAdmin("release", "open", "UNBEKANNT", "1", "1").Code);
        Assert.Equal(1, server.TryAdmin("release", "open", "SCOUT-TESTAPP", "27.0", "0.1.0.0").Code);
        Assert.Equal(1, server.TryAdmin("unsinn").Code);
        Assert.Null(server.TryAdmin("--urls=http://localhost:1").Code);
    }

    private async Task Submit(ReportPackage package) =>
        (await server.Client(ScoutServer.Alice).PostAsJsonAsync("/api/reports", package, JsonDefaults.Options)).EnsureSuccessStatusCode();
}
