using System.Text.RegularExpressions;

namespace WinPanel.Search;

/// <summary>Converts units, as in "10 km to miles".</summary>
public static partial class UnitConverter
{
    /// <param name="Size">How many of the first unit of its kind it is.</param>
    /// <param name="Start">Where its zero is, for temperatures.</param>
    private sealed record Unit(string Kind, string Sign, double Size, double Start = 0);

    private static readonly Dictionary<string, Unit> Units = [];

    static UnitConverter()
    {
        Add("length", ("m", 1, "meter meters metre metres"), ("km", 1000, "kilometer kilometers kilometre kilometres"),
            ("cm", 0.01, "centimeter centimeters centimetre centimetres"), ("mm", 0.001, "millimeter millimeters millimetre millimetres"),
            ("mi", 1609.344, "mile miles"), ("yd", 0.9144, "yard yards"), ("ft", 0.3048, "foot feet '"),
            ("in", 0.0254, "inch inches \""), ("nmi", 1852, "nautical"));
        Add("weight", ("kg", 1, "kilo kilos kilogram kilograms"), ("g", 0.001, "gram grams"), ("mg", 1e-6, "milligram milligrams"),
            ("t", 1000, "ton tons tonne tonnes"), ("lb", 0.45359237, "lbs pound pounds"), ("oz", 0.028349523125, "ounce ounces"),
            ("st", 6.35029318, "stone stones"));
        Add("volume", ("L", 1, "l liter liters litre litres"), ("mL", 0.001, "ml milliliter milliliters millilitre millilitres"),
            ("gal", 3.785411784, "gallon gallons"), ("qt", 0.946352946, "quart quarts"), ("pt", 0.473176473, "pint pints"),
            ("cups", 0.2365882365, "cup"), ("fl oz", 0.0295735295625, "floz"), ("tbsp", 0.01478676478125, "tablespoon tablespoons"),
            ("tsp", 0.00492892159375, "teaspoon teaspoons"));
        Add("area", ("m²", 1, "m2 sqm"), ("km²", 1e6, "km2"), ("ha", 1e4, "hectare hectares"), ("acres", 4046.8564224, "acre"),
            ("ft²", 0.09290304, "ft2 sqft"));
        Add("speed", ("km/h", 1 / 3.6, "kmh kph"), ("m/s", 1, "mps"), ("mph", 0.44704, ""), ("knots", 1852 / 3600.0, "knot kn"));
        Add("time", ("s", 1, "sec secs second seconds"), ("min", 60, "mins minute minutes"), ("h", 3600, "hr hrs hour hours"),
            ("days", 86400, "day"), ("weeks", 604800, "week"), ("years", 31557600, "year"));
        Add("data", ("B", 1, "byte bytes"), ("KB", 1e3, "kilobyte kilobytes"), ("MB", 1e6, "megabyte megabytes"),
            ("GB", 1e9, "gigabyte gigabytes"), ("TB", 1e12, "terabyte terabytes"), ("KiB", 1024, ""), ("MiB", 1048576, ""),
            ("GiB", 1073741824, ""), ("TiB", 1099511627776, ""));
        foreach (string name in "c °c celsius".Split(' ')) Units[name] = new("temperature", "°C", 1);
        foreach (string name in "f °f fahrenheit".Split(' ')) Units[name] = new("temperature", "°F", 5 / 9.0, -32);
        foreach (string name in "k kelvin".Split(' ')) Units[name] = new("temperature", "K", 1, -273.15);

        static void Add(string kind, params (string Sign, double Size, string Names)[] units)
        {
            foreach (var (sign, size, names) in units)
                foreach (string name in names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Append(sign.ToLowerInvariant()))
                    Units[name] = new Unit(kind, sign, size);
        }
    }

    /// <summary>Returns null when the text isn't a conversion.</summary>
    public static (string From, double Value, string Unit)? Convert(string text)
    {
        var match = Pattern().Match(text.Trim().ToLowerInvariant());
        if (!match.Success || !Calculator.TryReadNumber(match.Groups[1].Value, out double amount)) return null;
        if (Find(match.Groups[2].Value) is not { } from || Find(match.Groups[3].Value) is not { } to || from.Kind != to.Kind) return null;
        double value = (amount + from.Start) * from.Size / to.Size - to.Start;
        return ($"{Calculator.Format(amount, groups: true)} {from.Sign}", value, to.Sign);

        static Unit? Find(string name) => Units.GetValueOrDefault(name.Trim());
    }

    [GeneratedRegex("""^(-?[\d.,]+)\s*([^\d\s][^\s]*(?: oz)?)\s+(?:to|in|as|=)\s+(.+)$""")]
    private static partial Regex Pattern();
}
