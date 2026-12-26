using WinPanel.Docking;

namespace WinPanel;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Decided before WPF starts, so that the guard has no window that could hold up signing out.
        if (args is [TaskbarHider.GuardArgument, var id, var stateFile] && int.TryParse(id, out int panel))
            TaskbarHider.Guard(panel, stateFile);
        else
            App.Main();
    }
}
