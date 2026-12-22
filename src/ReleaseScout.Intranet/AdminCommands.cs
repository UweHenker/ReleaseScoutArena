using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ReleaseScout.Core;
using ReleaseScout.Intranet.Data;

namespace ReleaseScout.Intranet;

/// <summary>Einrichtung und Betrieb auf dem Server, bis RS-08 eine Oberfläche dafür bringt.</summary>
public static class AdminCommands
{
    private const string Usage = """
        Aufruf auf dem Server:
          participant set <DOMÄNE\Konto> <support|qa|admin> <Anzeigename>
          participant deactivate <DOMÄNE\Konto>
          participant list
          profile approve <Datei.profile.json>
          release open <Produkt-ID> <Release> <Build>
          release close <Produkt-ID> <Build>
          backup <Zieldatei>
          restore <Sicherungsdatei>      (Dienst vorher beenden)
        """;

    /// <summary>Führt einen Befehl aus. Liefert null, wenn die Argumente keinen Befehl enthalten.</summary>
    public static int? Run(string[] args, IConfiguration configuration, TextWriter output)
    {
        if (args.Length == 0 || args[0].StartsWith('-'))
            return null;
        try
        {
            output.WriteLine(Execute(args, DatabaseFile.From(configuration)));
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException
            or Microsoft.Data.Sqlite.SqliteException or DbUpdateException)
        {
            output.WriteLine(ex.Message);
            return 1;
        }
    }

    private static string Execute(string[] args, DatabaseFile file)
    {
        switch (args)
        {
            case ["participant", "set", var account, var roleName, var displayName]:
            {
                if (!Enum.GetNames<ParticipantRole>().Contains(roleName, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Die Rolle muss support, qa oder admin sein.");
                if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(displayName))
                    throw new InvalidOperationException("Konto und Anzeigename dürfen nicht leer sein.");
                var role = Enum.Parse<ParticipantRole>(roleName, ignoreCase: true);
                using var db = file.Open();
                var key = ParticipantClaims.Normalize(account);
                if (db.Participants.SingleOrDefault(p => p.Account == key) is { } existing)
                    (existing.DisplayName, existing.Role, existing.IsActive) = (displayName, role, true);
                else
                    db.Participants.Add(new() { Account = key, DisplayName = displayName, Role = role });
                db.SaveChanges();
                return $"{key} ist als {role} zugeordnet.";
            }

            case ["participant", "deactivate", var account]:
            {
                using var db = file.Open();
                var key = ParticipantClaims.Normalize(account);
                var participant = db.Participants.SingleOrDefault(p => p.Account == key)
                    ?? throw new InvalidOperationException($"{key} ist nicht zugeordnet.");
                participant.IsActive = false;
                db.SaveChanges();
                return $"{key} ist deaktiviert.";
            }

            case ["participant", "list"]:
            {
                using var db = file.Open();
                return string.Join(Environment.NewLine, db.Participants.OrderBy(p => p.Account).AsEnumerable()
                    .Select(p => $"{p.Account}\t{p.Role}\t{(p.IsActive ? "aktiv" : "deaktiviert")}\t{p.DisplayName}"));
            }

            case ["profile", "approve", var path]:
            {
                var profile = JsonSerializer.Deserialize<ApplicationProfile>(File.ReadAllText(path), JsonDefaults.Options)
                    ?? throw new JsonException("Die Datei ist leer.");
                if (profile.Validate() is { Count: > 0 } errors)
                    throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
                using var db = file.Open();
                if (db.Profiles.Any(p => p.ProfileId == profile.Id && p.Version == profile.Version))
                    throw new InvalidOperationException($"{profile.Id} Version {profile.Version} ist bereits freigegeben. Änderungen brauchen eine neue Version.");
                db.Profiles.Add(new()
                {
                    ProfileId = profile.Id,
                    Version = profile.Version,
                    ProductId = profile.ProductId,
                    ApplicationName = profile.DisplayName,
                    Environment = profile.Environment,
                });
                db.SaveChanges();
                return $"{profile.Id} Version {profile.Version} ist freigegeben.";
            }

            case ["release", "open", var productId, var name, var build]:
            {
                using var db = file.Open();
                if (!db.Profiles.Any(p => p.ProductId == productId))
                    throw new InvalidOperationException($"Für {productId} ist kein Profil freigegeben.");
                var release = db.Releases.SingleOrDefault(r => r.ProductId == productId && r.Build == build);
                if (release is null)
                    db.Releases.Add(release = new() { ProductId = productId, Name = name, Build = build });
                else if (release.Name != name)
                    throw new InvalidOperationException($"Build {build} gehört bereits zu Release {release.Name}.");
                release.IsOpen = true;
                db.SaveChanges();
                return $"{productId} {name} (Build {build}) ist offen.";
            }

            case ["release", "close", var productId, var build]:
            {
                using var db = file.Open();
                var release = db.Releases.SingleOrDefault(r => r.ProductId == productId && r.Build == build)
                    ?? throw new InvalidOperationException($"{productId} Build {build} ist nicht angelegt.");
                release.IsOpen = false;
                db.SaveChanges();
                return $"{productId} {release.Name} (Build {build}) ist geschlossen.";
            }

            case ["backup", var target]:
                file.Backup(target);
                return $"Sicherung geschrieben und geprüft: {Path.GetFullPath(target)}";

            case ["restore", var source]:
                return file.Restore(source) is { } previous
                    ? $"Wiederhergestellt. Bisheriger Stand: {previous}"
                    : "Wiederhergestellt.";

            default:
                throw new InvalidOperationException(Usage);
        }
    }
}
