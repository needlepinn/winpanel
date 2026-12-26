using System.Globalization;

namespace WinPanel.Search;

/// <summary>Works out sums such as "2 * (3 + 4)", "15% of 80" and "sqrt(2)".</summary>
public sealed class Calculator
{
    private readonly string _text;
    private int _at;
    private bool _hasOperation;

    private Calculator(string text) => _text = text;

    /// <summary>Returns null when the text isn't a sum.</summary>
    public static double? Evaluate(string text)
    {
        if (DateOnly.TryParse(text, out _)) return null; // 2026-12-26 is a date
        var reader = new Calculator(text.ToLowerInvariant().TrimEnd('=', ' ')
            .Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace("**", "^"));
        try
        {
            double value = reader.Sum();
            return reader.IsAtEnd && reader._hasOperation && double.IsFinite(value) ? value : null;
        }
        catch (FormatException) { return null; }
    }

    /// <summary>Writes a number the way the region in Windows does.</summary>
    /// <param name="digits">How many digits count.</param>
    public static string Format(double value, bool groups, int digits = 12)
    {
        value = double.Parse(value.ToString($"G{digits}", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (value != 0 && Math.Abs(value) is >= 1e15 or < 1e-9) return value.ToString("G10");
        return value.ToString(groups ? "#,0.############" : "0.############");
    }

    /// <summary>Reads a number that uses the decimal sign of the region, or a point.</summary>
    public static bool TryReadNumber(string text, out double value)
    {
        var format = CultureInfo.CurrentCulture.NumberFormat;
        string group = format.NumberDecimalSeparator == "," ? "." : ",";
        string[] parts = text.Split(group);
        // Groups have three digits, as in 1,500. Otherwise it must be a decimal sign.
        bool isGrouped = parts.Length > 1 && parts[0].Length is > 0 and <= 3
            && parts.Skip(1).All(part => part.Split(format.NumberDecimalSeparator)[0].Length == 3);
        text = isGrouped ? string.Concat(parts) : text.Replace(group, format.NumberDecimalSeparator);
        return double.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, format, out value);
    }

    private bool IsAtEnd
    {
        get
        {
            while (_at < _text.Length && _text[_at] == ' ') _at++;
            return _at == _text.Length;
        }
    }

    private bool Take(string wanted)
    {
        if (IsAtEnd || string.CompareOrdinal(_text, _at, wanted, 0, wanted.Length) != 0) return false;
        _at += wanted.Length;
        return true;
    }

    private bool TakeOperation(string sign) => Take(sign) && (_hasOperation = true);

    private double Sum()
    {
        double value = Product(out _);
        while (true)
        {
            int sign = TakeOperation("+") ? 1 : TakeOperation("-") ? -1 : 0;
            if (sign == 0) return value;
            double next = Product(out bool isPercent);
            value += sign * (isPercent ? value * next : next); // 200 + 10% is 220
        }
    }

    private double Product(out bool isPercent)
    {
        double value = Signed(out isPercent);
        while (true)
        {
            if (TakeOperation("*") || TakeOperation("of ") || TakeOperation("x")) value *= Signed(out _);
            else if (TakeOperation("/")) value /= Signed(out _);
            else return value;
            isPercent = false;
        }
    }

    private double Signed(out bool isPercent)
    {
        if (Take("-")) return -Signed(out isPercent);
        if (Take("+")) return Signed(out isPercent);
        double value = Single();
        if (isPercent = TakeOperation("%")) value /= 100;
        return TakeOperation("^") ? Math.Pow(value, Signed(out _)) : value;
    }

    private double Single()
    {
        if (Take("(")) return Closed();
        if (Take("pi") || Take("π")) return Math.PI;
        foreach (var (name, function) in Functions)
        {
            if (!Take(name)) continue;
            _hasOperation = true;
            return function(Take("(") ? Closed() : Single());
        }

        int start = IsAtEnd ? _at : _at;
        while (_at < _text.Length && (char.IsAsciiDigit(_text[_at]) || _text[_at] is '.' or ',')) _at++;
        return TryReadNumber(_text[start.._at], out double number) ? number : throw new FormatException();
    }

    private double Closed()
    {
        double value = Sum();
        return Take(")") || IsAtEnd ? value : throw new FormatException(); // the last bracket can be left out
    }

    private static readonly (string, Func<double, double>)[] Functions =
    [
        ("sqrt", Math.Sqrt), ("√", Math.Sqrt), ("abs", Math.Abs), ("round", Math.Round),
        ("ln", Math.Log), ("log", Math.Log10), ("sin", Math.Sin), ("cos", Math.Cos), ("tan", Math.Tan),
    ];
}
