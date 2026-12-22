using System.Security.Principal;

namespace ReleaseScout.Intranet;

public interface IAccountDirectory
{
    /// <summary>Liefert die von Windows verwendete Schreibweise eines bestehenden Kontos.</summary>
    string Resolve(string account);
}

public sealed class AccountDirectory : IAccountDirectory
{
    public string Resolve(string account)
    {
        account = account.Trim();
        if (account.Split('\\') is not [{ Length: > 0 }, { Length: > 0 }])
            throw new RuleViolationException(@"Bitte das Konto als DOMÄNE\Name angeben.");
        if (!OperatingSystem.IsWindows())
            return account;
        try
        {
            // Hin und zurück, damit die gespeicherte Schreibweise der Anmeldung entspricht.
            return new NTAccount(account).Translate(typeof(SecurityIdentifier)).Translate(typeof(NTAccount)).Value;
        }
        catch (Exception ex) when (ex is SystemException)
        {
            throw new RuleViolationException($"Windows kennt das Konto {account} nicht oder kann es gerade nicht prüfen.");
        }
    }
}
