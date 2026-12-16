using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BrandStudio.App.ViewModels;

/// <summary>Convertidores específicos de las pantallas de clientes y temas.</summary>
public static class ClientsVisibility
{
    /// <summary>Visible cuando no hay perfiles y no se está creando ninguno (estado vacío).</summary>
    public static readonly IMultiValueConverter NoProfilesNoEditor = new Multi(v => v[0] is false && v[1] is null or false);
    /// <summary>Visible cuando hay perfiles o un perfil en edición.</summary>
    public static readonly IMultiValueConverter HasContent = new Multi(v => v[0] is true || v[1] is not (null or false));
    /// <summary>true si el valor no es nulo.</summary>
    public static readonly IValueConverter NotNull = new Single(v => v is not null);
    /// <summary>Índice base 0 → número base 1 (para listas numeradas).</summary>
    public static readonly IValueConverter OneBased = new Single(v => v is int i ? (i + 1).ToString() : "");
    /// <summary>Opacidad atenuada cuando el valor es false.</summary>
    public static readonly IValueConverter DimIfFalse = new Single(v => v is false ? 0.35 : 1.0);

    private sealed class Multi(Func<object[], bool> f) : IMultiValueConverter
    {
        public object Convert(object[] values, Type t, object? p, CultureInfo c) => f(values) ? Visibility.Visible : Visibility.Collapsed;
        public object[] ConvertBack(object value, Type[] t, object? p, CultureInfo c) => [];
    }

    private sealed class Single(Func<object?, object> f) : IValueConverter
    {
        public object Convert(object? value, Type t, object? p, CultureInfo c) => f(value);
        public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    }
}
