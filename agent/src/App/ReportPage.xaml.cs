using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>"Report a problem". Its data is the <see cref="IReportHost"/> whose report it shows.</summary>
internal sealed partial class ReportPage : UserControl
{
    public ReportPage()
    {
        InitializeComponent();
        // The keyboard's and the context menu's, before the text box does it itself.
        CommandManager.AddPreviewExecutedHandler(this, OnClipboard);
        CommandManager.AddPreviewCanExecuteHandler(this, OnMayPaste);
    }

    private IReportHost Model => (IReportHost)DataContext;

    // The text first: a screen reader begins with what is sent.
    private void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Keyboard.Focus(Report));
    }

    private void OnCopy(object sender, RoutedEventArgs e) => Model.CopyReport();

    // Any of them can wait for another program, so the window's guard against the pen has to know of it. Otherwise they
    // do what they always do: without a selection, nothing.
    private void OnClipboard(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.OriginalSource is not TextBox box)
            return;
        if (e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Cut)
        {
            e.Handled = true;
            var isCopied = box.SelectionLength > 0 && Model.CopyReport(box.SelectedText);
            if (isCopied && e.Command == ApplicationCommands.Cut && !box.IsReadOnly)
                box.SelectedText = "";
        }
        else if (e.Command == ApplicationCommands.Paste)
        {
            e.Handled = true;
            if (!box.IsReadOnly)
                Insert(box, Model.PasteIntoReport());
        }
    }

    // The text box would look at the clipboard to answer, and could wait for it unseen.
    private void OnMayPaste(object sender, CanExecuteRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Paste || e.OriginalSource is not TextBox box)
            return;
        e.CanExecute = !box.IsReadOnly;
        e.Handled = true;
    }

    // As a paste does it: in the place of the selection, as much as there is room for, and the caret after it.
    private static void Insert(TextBox box, string text)
    {
        var room = Math.Max(0, box.MaxLength - (box.Text.Length - box.SelectionLength));
        if (text.Length > room)
            text = text[..(room > 0 && char.IsHighSurrogate(text[room - 1]) ? room - 1 : room)];
        if (text.Length == 0)
            return;
        box.SelectedText = text;
        box.Select(box.SelectionStart + box.SelectionLength, 0);
    }

    private void OnDelete(object sender, RoutedEventArgs e) => Model.DeleteLog();

    private void OnBack(object sender, RoutedEventArgs e) => Model.CloseReport();

    // A live region speaks only when it says that it changed.
    private void OnSaid(object sender, DataTransferEventArgs e) =>
        UIElementAutomationPeer.CreatePeerForElement((TextBlock)sender)
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
}
