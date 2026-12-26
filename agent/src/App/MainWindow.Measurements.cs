#if DEBUG
using System.Windows.Data;

namespace Umbrapen.App;

/// <summary>The page of the delay table, in development builds.</summary>
internal sealed partial class MainWindow
{
    partial void AddMeasurements()
    {
        var page = new MeasurementsPage();
        page.SetBinding(VisibilityProperty, new Binding(nameof(WindowModel.Page))
        {
            Converter = (IValueConverter)FindResource("ShownIn"),
            ConverterParameter = nameof(WindowPage.Measurements),
        });
        Root.Children.Add(page);
    }
}
#endif
