// -----------------------------------------------------------------------
//  <copyright file="ModuleVisibilityConverter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SimuKit.Studio;

/// <summary>Shows a module pane for any listed navigation identifier.</summary>
public sealed class ModuleVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (parameter as string ?? string.Empty).Split(',').Contains(value as string, StringComparer.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
