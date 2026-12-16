using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;
using Windows.UI.Core;

namespace ChurchPresenter.Features.Show.Sidebar;

// Items pane keyboard (LIB-068). Up, Down, Shift, and Ctrl+click selection come from the ListView. These keys are added.
// A key from the rename box never reaches this handler because it stops in that TextBox. The filter box is in the header, outside this list.
public sealed partial class SourceItemsView
{
    private void ItemsList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || ViewModel is not { } vm || e.OriginalSource is TextBox)
            return;

        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var command = ctrl ? CtrlCommand(vm, e.Key) : PlainCommand(vm, e.Key);
        if (command == null)
            return;

        e.Handled = true;
        command.Execute(null);
    }

    private static System.Windows.Input.ICommand? PlainCommand(SourceItemsViewModel vm, VirtualKey key) => key switch
    {
        VirtualKey.Enter => vm.ActivateCommand,
        VirtualKey.F2 => vm.BeginRenameCommand,
        VirtualKey.Delete => vm.DeleteSelectedCommand,
        VirtualKey.Escape => vm.ClearSelectionCommand,
        _ => null,
    };

    private static System.Windows.Input.ICommand? CtrlCommand(SourceItemsViewModel vm, VirtualKey key) => key switch
    {
        VirtualKey.C => vm.CopySelectedCommand,
        VirtualKey.V => vm.PasteAfterSelectionCommand,
        VirtualKey.D => vm.DuplicateSelectedCommand,
        VirtualKey.A => vm.SelectAllCommand,
        VirtualKey.N => vm.IsLibrarySource ? vm.NewPresentationCommand : null,
        _ => null,
    };
}
