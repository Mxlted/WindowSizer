using System.Windows.Controls;
namespace WindowSizer.Views;

public partial class WorkspaceView : UserControl
{
    public WorkspaceView() => InitializeComponent();
    public void FocusSearch() { Search.Focus(); Search.SelectAll(); }
}
