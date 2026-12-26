using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>"Undo and buttons" and "Part of the screen". Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class PenSwitchesPage : UserControl
{
    public PenSwitchesPage()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is WindowModel before)
                before.PropertyChanged -= OnModelChanged;
            if (e.NewValue is WindowModel model)
                model.PropertyChanged += OnModelChanged;
        };
    }

    // The two pages share one frame, and so its place.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindowModel.Page))
            Frame.ScrollToStart();
    }

    private void OnBack(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).OpenPen();
}
