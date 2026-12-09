// -----------------------------------------------------------------------
//  <copyright file="WpfStudioDispatcher.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using SimuKit.Studio.Core;
using System.Windows;
using System.Windows.Threading;

namespace SimuKit.Studio;

internal sealed class WpfStudioDispatcher : IStudioDispatcher
{
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Application.Current.Dispatcher.BeginInvoke(action, DispatcherPriority.Background);
    }
}
