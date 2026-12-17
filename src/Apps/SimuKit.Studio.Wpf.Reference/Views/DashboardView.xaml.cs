// -----------------------------------------------------------------------
//  <copyright file="DashboardView.xaml.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Windows.Controls;

namespace SimuKit.Studio.Views;

/// <summary>Production dashboard presentation bound to the existing Studio shell view model.</summary>
public partial class DashboardView : UserControl
{
    /// <summary>Loads the production dashboard visual tree.</summary>
    public DashboardView() => InitializeComponent();
}
