using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;

namespace BrandStudio.App.Converters;

public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var b = value is true;
        if (Invert) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => value is Visibility v && (v == Visibility.Visible) != Invert;
}

public sealed class NullToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var has = value switch { null => false, string s => s.Length > 0, ICollection col => col.Count > 0, int i => i != 0, _ => true };
        if (Invert) has = !has;
        return has ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class InverseBool : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is not true;
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => value is not true;
}

/// <summary>Compara un valor (normalmente enum) con el parámetro: útil para RadioButton.IsChecked.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value?.ToString() == p?.ToString();
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c)
    {
        if (value is not true || p is null) return Binding.DoNothing;
        return t.IsEnum ? Enum.Parse(Nullable.GetUnderlyingType(t) ?? t, p.ToString()!) : p;
    }
}

public sealed class EqualsToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var eq = (p?.ToString() ?? "").Split('|').Contains(value?.ToString());
        return eq != Invert ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Convierte un HEX o ColorValue en pincel (con caché para listas largas).</summary>
public sealed class HexToBrush : IValueConverter
{
    private static readonly Dictionary<string, SolidColorBrush> Cache = new(StringComparer.OrdinalIgnoreCase);
    public static SolidColorBrush Get(string? hex)
    {
        if (string.IsNullOrEmpty(hex) || !ColorValue.TryParse(hex, out var cv)) return Brushes.Transparent;
        var key = cv.HexWithAlpha;
        if (Cache.TryGetValue(key, out var b)) return b;
        b = new SolidColorBrush(Color.FromArgb(cv.A, cv.R, cv.G, cv.B));
        b.Freeze();
        if (Cache.Count < 4096) Cache[key] = b;
        return b;
    }
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value switch
    {
        ColorValue cv => Get(cv.HexWithAlpha),
        string s => Get(s),
        _ => Brushes.Transparent,
    };
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Color de texto legible (oscuro o blanco) sobre un color de fondo.</summary>
public sealed class ContrastForeground : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        ColorValue? cv = value switch { ColorValue v => v, string s when ColorValue.TryParse(s, out var x) => x, _ => null };
        if (cv is null) return Brushes.Black;
        return ColorMath.RelativeLuminance(cv.Value) > 0.4 ? HexToBrush.Get("#1F2937") : Brushes.White;
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Estados (trabajo, operación, comprobación, contraste, clasificación) → pincel de fondo/primer plano suave.</summary>
public sealed class StatusBrush : IValueConverter
{
    public bool Foreground { get; set; }
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var kind = value switch
        {
            JobStatus.Validated => "ok",
            JobStatus.CompletedWithWarnings or JobStatus.PendingManualValidation or JobStatus.WaitingForUser => "warn",
            JobStatus.Failed => "err",
            JobStatus.Running => "info",
            JobStatus.Cancelled or JobStatus.Skipped or JobStatus.Pending => "neutral",
            OperationStatus.Apply => "ok",
            OperationStatus.Protected => "warn",
            OperationStatus.Unsupported => "err",
            OperationStatus.Excluded or OperationStatus.Warning => "neutral",
            CheckStatus.Passed => "ok",
            CheckStatus.Warning => "warn",
            CheckStatus.Failed => "err",
            CheckStatus.Skipped => "neutral",
            ContrastResult.Pass => "ok",
            ContrastResult.Fail => "err",
            ContrastResult.Indeterminate => "neutral",
            SemanticClass.Semantic => "err",
            SemanticClass.Ambiguous => "warn",
            SemanticClass.Conditional => "info",
            SemanticClass.Corporate => "ok",
            SemanticClass.Neutral => "neutral",
            string s => s,
            _ => "neutral",
        };
        var key = (kind, Foreground) switch
        {
            ("ok", false) => "B.SuccessSoft", ("ok", true) => "B.SuccessText",
            ("warn", false) => "B.WarningSoft", ("warn", true) => "B.WarningText",
            ("err", false) => "B.ErrorSoft", ("err", true) => "B.ErrorText",
            ("info", false) => "B.InfoSoft", ("info", true) => "B.InfoText",
            (_, false) => "B.SurfaceSunken", (_, true) => "B.TextSecondary",
        };
        return Application.Current.Resources[key];
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class FileSizeConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var b = value switch { long l => l, int i => i, _ => 0L };
        return b switch
        {
            < 1024 => $"{b} B",
            < 1024 * 1024 => $"{b / 1024.0:0.#} KB",
            < 1024L * 1024 * 1024 => $"{b / 1048576.0:0.#} MB",
            _ => $"{b / 1073741824.0:0.##} GB",
        };
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class PercentToWidth : IMultiValueConverter
{
    public object Convert(object[] values, Type t, object? p, CultureInfo c)
    {
        if (values.Length < 2 || values[0] is not double v || values[1] is not double w) return 0.0;
        return Math.Max(0, Math.Min(1, v / 100.0)) * w;
    }
    public object[] ConvertBack(object value, Type[] t, object? p, CultureInfo c) => [];
}

/// <summary>Estado de un paso del asistente: values[0] = índice del paso, values[1] = paso actual (enum), values[2] = máximo alcanzado.</summary>
public sealed class StepStateConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type t, object? p, CultureInfo c)
    {
        if (values.Length < 3 || values[0] is not int index) return "todo";
        var current = values[1] is Enum e ? System.Convert.ToInt32(e) : -1;
        var max = values[2] is int m ? m : 0;
        return index == current ? "current" : index < current || index <= max ? "done" : "todo";
    }
    public object[] ConvertBack(object value, Type[] t, object? p, CultureInfo c) => [];
}

/// <summary>Índice 0-based → número de paso 1-based.</summary>
public sealed class PlusOne : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is int i ? (i + 1).ToString(c) : "";
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Ratio 0..1 → ancho en píxeles (parámetro: ancho total); mínimo visible de 2 px si es mayor que 0.</summary>
public sealed class ShareToWidth : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var total = double.TryParse(p?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 100;
        if (value is not double d || d <= 0) return 0.0;
        return Math.Max(2, Math.Min(1, d) * total);
    }
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Ratio 0..1 → porcentaje con formato.</summary>
public sealed class PercentLabel : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is double d ? d.ToString("P0", c) : "";
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class NullToBool : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is not null;
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}
