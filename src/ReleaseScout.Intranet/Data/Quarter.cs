using System.Globalization;

namespace ReleaseScout.Intranet.Data;

/// <summary>Kalenderquartal in der Zeitzone des Servers.</summary>
public readonly record struct Quarter(int Year, int Number)
{
    /// <summary>Sortierbarer Wert für Datenbank und Adressen, etwa 20264.</summary>
    public int Key => Year * 10 + Number;

    public static Quarter FromKey(int key) => new(key / 10, key % 10);

    public static Quarter Current(TimeProvider time)
    {
        var now = time.GetLocalNow();
        return new(now.Year, (now.Month + 2) / 3);
    }

    public static bool TryParse(string? value, out Quarter quarter)
    {
        var valid = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var key)
            && key / 10 is >= 2000 and <= 9999 && key % 10 is >= 1 and <= 4;
        quarter = valid ? FromKey(key) : default;
        return valid;
    }

    public override string ToString() => $"{Number}. Quartal {Year}";
}
