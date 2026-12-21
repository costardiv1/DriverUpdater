using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using DriverUpdater.Core.Models;

namespace DriverUpdater.App.Converters;

public abstract class OneWayConverter : IValueConverter
{
    public abstract object Convert(object? value, Type targetType, object? parameter, CultureInfo culture);
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True quando o driver tem mais que N anos (parâmetro, padrão 3).</summary>
public sealed class IsOldDriverConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var limit = double.TryParse(parameter as string, NumberStyles.Any, CultureInfo.InvariantCulture, out var p) ? p : 3;
        return value is double age && age > limit;
    }
}

/// <summary>Visível para true, número maior que zero ou texto não vazio.</summary>
public sealed class ToVisibilityConverter : OneWayConverter
{
    public bool Invert { get; set; }
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool on = value switch { bool b => b, int n => n > 0, string s => s.Length > 0, _ => value is not null };
        return on ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }
}

public sealed class OutcomeTextConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        InstallOutcome.Succeeded => "Instalada",
        InstallOutcome.SucceededWithErrors => "Instalada com avisos",
        InstallOutcome.Failed => "Falhou",
        InstallOutcome.Aborted => "Cancelada",
        _ => "Desconhecido",
    };
}

/// <summary>Pasta "2026-12-21_20-35-00" vira "21/12/2026 às 20:35".</summary>
public sealed class BackupNameConverter : OneWayConverter
{
    public override object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var name = Path.GetFileName(value as string ?? "");
        return DateTime.TryParseExact(name, "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? $"{d:dd/MM/yyyy} às {d:HH:mm}" : name;
    }
}
