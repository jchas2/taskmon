using System.Drawing;

namespace Task.Monitor.System.Controls.ListView;

public sealed class ViewPort
{
    public Rectangle Bounds          { get; set; }

    public int CurrentPageIndex      { get; set; }

    public int PreviousSelectedIndex { get; set; } = -1;

    public void Reset()
    {
        CurrentPageIndex      = 0;
        SelectedIndex         = -1;
        PreviousSelectedIndex = -1;
        RowCount              = 0;
        Bounds                = new Rectangle();
    }

    public int RowCount              { get; set; }

    public int SelectedIndex         { get; set; } = -1;
}
