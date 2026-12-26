#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Umbrapen.App;

/// <summary>The row that leads to the delay table, in development builds.</summary>
internal sealed partial class HomePage
{
    partial void AddMeasurements()
    {
        var row = new Button { Content = "Measurements" };
        row.SetResourceReference(StyleProperty, "Row");
        row.SetBinding(VisibilityProperty, new Binding(nameof(WindowModel.Delay))
        {
            Converter = (IValueConverter)FindResource("ShownIn"),
        });
        row.Click += (_, _) => Model.OpenMeasurements();
        // Before "Report a problem", which stays the last one, without a line under it.
        Rows.Children.Insert(Rows.Children.Count - 1, row);
    }
}
#endif
