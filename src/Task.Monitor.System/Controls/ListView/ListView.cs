using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Controls.Chart;

namespace Task.Monitor.System.Controls.ListView;

public class ListView : Control
{
    // The Collections act as a proxy for updates to the underlying List<T>.
    // This provides a clean api for interacting with Collections on the ListView
    // control, similar to the Win32 ListView common control. 
    private readonly ListViewColumnHeaderCollection columnHeaderCollection;
    private readonly ListViewItemCollection         itemCollection;

    // The containers holding the List<T> for rendering. We don't expose them via a public api.
    private List<ListViewColumnHeader> columnHeaders = [];
    private List<ListViewItem>         items         = [];

    private ViewPort viewPort = new();

    private readonly AnsiScreenBuffer frame = new();

    private const int DefaultColumnWidth = 30;
    private const int DefaultHeaderWidth = 80;

    private const char AnsiEscape   = '\u001b';
    private const char MetreBarChar = '|';
    private const char MetreDotChar = '\u28FF';

    private const string CheckedText   = "[x] ";
    private const string UnCheckedText = "[ ] ";

    public const int CheckboxWidth = 4;

    public const string FooterItemGap = "   ";

    private Color? borderBackgroundColour;

    public event EventHandler<ListViewItemEventArgs>? ItemClicked;
    public event EventHandler<ListViewItemEventArgs>? ItemSelected;

    public ListView(ISystemTerminal terminal)
        : base(terminal)
    {
        itemCollection         = new ListViewItemCollection(this);
        columnHeaderCollection = new ListViewColumnHeaderCollection(this);

        EnableRowSelect   = true;
        EnableScroll      = true;
        ShowBorder        = true;
        ShowColumnHeaders = true;
    }

    private void AppendMetreCells(
        MetreControlStyle style,
        int               count,
        Color             colour,
        Color             background)
    {
        if (style == MetreControlStyle.Blocks) {
            frame.SetColour(colour, colour);
            frame.Append(' ', count);
            frame.SetColour(colour, background);
            return;
        }

        frame.SetColour(colour, background);
        frame.Append(style == MetreControlStyle.Bars ? MetreBarChar : MetreDotChar, count);
    }

    public Color BackgroundHighlightColour { get; set; } = ConsolePalette.White;

    public Color BackgroundHighlightInactiveColour { get; set; } = ConsolePalette.Gray;

    public Color BorderBackgroundColour
    {
        get => borderBackgroundColour ?? BackgroundColour;
        set => borderBackgroundColour = value;
    }

    public override Color BorderColour
    {
        get => BorderForegroundColour;
        set => BorderForegroundColour = value;
    }

    public Color BorderForegroundColour { get; set; } = ConsolePalette.White;

    private void CalculateViewPortBounds()
    {
        int inset = ShowBorder ? 1 : 0;

        int y = ShowColumnHeaders
            ? Y + inset + 1
            : Y + inset;

        viewPort.Bounds = new Rectangle(
            X + inset,
            y,
            Width - inset * 2,
            Height - inset * 2);

        viewPort.RowCount = ShowColumnHeaders
            ? viewPort.Bounds.Height - 1
            : viewPort.Bounds.Height;

        if (viewPort.CurrentPageIndex > Math.Max(0, items.Count - viewPort.RowCount)) {
            viewPort.CurrentPageIndex = Math.Max(0, items.Count - viewPort.RowCount);
        }
    }
    
    internal void ClearColumnHeaders() => columnHeaders.Clear();

    internal void ClearItems()
    {
        items.Clear();
        viewPort.Reset();
    }

    internal int ColumnHeaderCount => columnHeaders.Count;

    public ListViewColumnHeaderCollection ColumnHeaders => columnHeaderCollection;
    
    internal bool Contains(ListViewColumnHeader columnHeader) =>
        columnHeaders.Contains(columnHeader);
    
    internal bool Contains(ListViewItem item) =>
        items.Contains(item);
    
    private void DoScroll(ConsoleKey consoleKey, out bool redrawAllItems)
    {
        redrawAllItems                 = false;
        viewPort.PreviousSelectedIndex = viewPort.SelectedIndex;

        switch (consoleKey) {
            case ConsoleKey.DownArrow:
                if (viewPort.SelectedIndex != items.Count - 1) {
                    viewPort.SelectedIndex++;
                    
                    if (viewPort.SelectedIndex - viewPort.CurrentPageIndex >= viewPort.RowCount) {
                        if (viewPort.CurrentPageIndex <= items.Count - viewPort.RowCount) {
                            viewPort.CurrentPageIndex++;
                            redrawAllItems = true;
                        }
                    }
                }
                break;
            
            case ConsoleKey.UpArrow:
                if (viewPort.SelectedIndex != 0) {
                    viewPort.SelectedIndex--;

                    if (viewPort.SelectedIndex <= viewPort.CurrentPageIndex - 1 && viewPort.CurrentPageIndex != 0) {
                        viewPort.CurrentPageIndex--;
                        redrawAllItems = true;
                    }
                }
                break;
            
            case ConsoleKey.PageDown:
                if (viewPort.SelectedIndex != items.Count - 1) {
                    viewPort.SelectedIndex += viewPort.RowCount;
                    
                    if (viewPort.SelectedIndex > items.Count - 1) {
                        viewPort.SelectedIndex = items.Count - 1;
                    }
                    
                    if (viewPort.SelectedIndex - viewPort.CurrentPageIndex >= viewPort.RowCount) {
                        viewPort.CurrentPageIndex = Math.Min(items.Count - viewPort.RowCount, viewPort.SelectedIndex - viewPort.RowCount + 1);
                        redrawAllItems            = true;
                    }
                }
                break;
            
            case ConsoleKey.PageUp:
                if (viewPort.SelectedIndex != 0) {
                    if (viewPort.SelectedIndex > viewPort.RowCount) {
                        viewPort.SelectedIndex -= viewPort.RowCount;
                    }
                    else {
                        viewPort.SelectedIndex = 0;
                    }
                    
                    if (viewPort.SelectedIndex <= viewPort.CurrentPageIndex - 1 && viewPort.CurrentPageIndex != 0) {
                        viewPort.CurrentPageIndex = Math.Max(0, viewPort.SelectedIndex);
                        redrawAllItems            = true;
                    }
                }
                break;
        }
    }

    private void DrawBorder()
    {
        if (Width < 2 || Height < 2) {
            return;
        }

        int innerWidth        = Width - 2;
        string highlightLabel = string.IsNullOrEmpty(HeaderHighlightText) ? string.Empty : $" {HeaderHighlightText} ";
        string headerLabel    = string.IsNullOrEmpty(HeaderText) ? string.Empty : $" {HeaderText} ";
        int highlightLabelLen = Math.Min(highlightLabel.Length, innerWidth);
        int headerLabelLen    = Math.Min(headerLabel.Length, innerWidth - highlightLabelLen);
        int headerLeftDashes  = (innerWidth - highlightLabelLen - headerLabelLen) / 2;
        int headerRightDashes = innerWidth - highlightLabelLen - headerLabelLen - headerLeftDashes;

        frame.MoveTo(X, Y);
        SetBorderColour();
        frame.Append('\u256D');
        frame.Append('\u2500', headerLeftDashes);

        if (highlightLabelLen > 0) {
            frame.SetColour(ForegroundHighlightColour, BackgroundHighlightColour);
            frame.Append(highlightLabelLen < highlightLabel.Length ? highlightLabel[..highlightLabelLen] : highlightLabel);
        }

        frame.SetColour(ForegroundColour, BorderBackgroundColour);
        frame.Append(headerLabelLen < headerLabel.Length ? headerLabel[..headerLabelLen] : headerLabel);
        SetBorderColour();
        frame.Append('\u2500', headerRightDashes);
        frame.Append('\u256E');

        (int upRow, int downRow) = GetScrollIndicatorRows();

        for (int row = 1; row < Height - 1; row++) {
            int y = Y + row;

            frame.MoveTo(X, y);
            SetBorderColour();
            frame.Append('\u2502');

            frame.MoveTo(X + Width - 1, y);
            frame.Append(y == upRow 
                ? '\u25b2' 
                : y == downRow 
                    ? '\u25bc' 
                    : '\u2502');
        }

        string footerLabel    = string.IsNullOrEmpty(FooterText) ? string.Empty : $" {FooterText} ";
        int footerLabelLen    = FitFooterLabel(footerLabel, innerWidth, out int footerLabelWidth);
        int footerLeftDashes  = (innerWidth - footerLabelWidth) / 2;
        int footerRightDashes = innerWidth - footerLabelWidth - footerLeftDashes;

        frame.MoveTo(X, Y + Height - 1);
        SetBorderColour();
        frame.Append('\u2570');
        frame.Append('\u2500', footerLeftDashes);
        frame.SetColour(ForegroundColour, BorderBackgroundColour);
        frame.Append(footerLabel.AsSpan(0, footerLabelLen));

        if (footerLabel.Contains(AnsiEscape)) {
            frame.ResetColour();
        }

        SetBorderColour();
        frame.Append('\u2500', footerRightDashes);
        frame.Append('\u256F');
    }

    private void DrawEmptyListView()
    {
        for (int i = 0; i < viewPort.RowCount; i++) {
            frame.MoveTo(viewPort.Bounds.X, viewPort.Bounds.Y + i);
            frame.SetColour(ForegroundColour, BackgroundColour);
            frame.Append(' ', viewPort.Bounds.Width);
        }

        if (string.IsNullOrWhiteSpace(EmptyListViewText)) {
            return;
        }

        int    width = Math.Max(0, viewPort.Bounds.Width);
        string text  = EmptyListViewText.Length > width ? EmptyListViewText[..width] : EmptyListViewText;
        Point  p     = new(viewPort.Bounds.X + (width - text.Length) / 2, Y + (Height / 2));

        frame.MoveTo(p.X, p.Y);
        frame.SetColour(ForegroundColour, BackgroundColour);
        frame.Append(text);
    }

    private void DrawHeader()
    {
        frame.MoveTo(viewPort.Bounds.X, viewPort.Bounds.Y - 1);
        frame.SetColour(HeaderForegroundColour, HeaderBackgroundColour);

        if (ColumnHeaderCount == 0) {
            frame.Append(' ', viewPort.Bounds.Width);
            return;
        }

        int c = 0;

        if (ShowCheckboxes) {
            frame.Append(' ', CheckboxWidth);
            c += CheckboxWidth;
        }

        for (int i = 0; i < ColumnHeaderCount; i++) {
            if (columnHeaders[i].Width == 0) {
                continue;
            }
            
            if (c + columnHeaders[i].Width > viewPort.Bounds.Width) {
                break;
            }

            int colWidth      = columnHeaders[i].Width;
            var text          = columnHeaders[i].Text;
            bool rightAligned = columnHeaders[i].RightAligned;

            string columnStr  = FormatColumnCell(text, colWidth, rightAligned);
            
            Color foreground  = columnHeaders[i].ForegroundColour ?? HeaderForegroundColour;
            Color background  = columnHeaders[i].BackgroundColour ?? HeaderBackgroundColour;

            frame.SetColour(foreground, background);
            frame.Append(columnStr);
            
            c += colWidth;
        }

        frame.SetColour(HeaderForegroundColour, HeaderBackgroundColour);
        frame.Append(' ', viewPort.Bounds.Width - c);
    }

    private void DrawItem(
        ListViewItem item,
        int          top,
        bool         highlight)
    {
        frame.MoveTo(viewPort.Bounds.X, top);

        bool selected = highlight && EnableRowSelect;
        (Color selectionForeground, Color selectionBackground) = SelectionColours();

        int c = 0;

        if (ShowCheckboxes) {
            frame.SetColour(
                selected 
                    ? selectionForeground 
                    : ForegroundColour,
                selected 
                    ? selectionBackground 
                    : BackgroundColour);
            
            frame.Append(item.Checked 
                ? CheckedText 
                : UnCheckedText);
            
            c += CheckboxWidth;
        }

        for (int i = 0; i < item.SubItemCount; i++) {
            if (i < ColumnHeaderCount && columnHeaders[i].Width == 0) {
                continue;
            }

            ListViewSubItem subItem = item.SubItems[i];

            ListViewColumnHeader? columnHeader = i < ColumnHeaderCount ? columnHeaders[i] : null;

            bool isMetre     = columnHeader is { ColumnStyle: ListViewColumnStyle.Metre };
            int  columnWidth = columnHeader?.Width ?? DefaultColumnWidth;

            if (c + columnWidth > viewPort.Bounds.Width) {
                break;
            }

            bool keepsOwnColours = isMetre || !SameColour(subItem.BackgroundColor, BackgroundColour);

            Color foregroundColour;
            Color backgroundColour;

            if (selected && !keepsOwnColours) {
                foregroundColour = selectionForeground;
                backgroundColour = selectionBackground;
            }
            else {
                foregroundColour = subItem.ForegroundColor;
                backgroundColour = subItem.BackgroundColor;
            }

            if (isMetre && TryGetMetreCells(subItem.Text, columnWidth - 1, out int filledCells)) {
                AppendMetreCells(
                    columnHeader!.MetreStyle,
                    filledCells,
                    foregroundColour,
                    backgroundColour);

                frame.Append(' ', columnWidth - filledCells);
            }
            else {
                frame.SetColour(foregroundColour, backgroundColour);
                frame.Append(FormatColumnCell(subItem.Text, columnWidth, columnHeader?.RightAligned ?? false));
            }

            c += columnWidth;
        }

        if (selected) {
            frame.SetColour(selectionForeground, selectionBackground);
        }
        else {
            frame.SetColour(ForegroundColour, item.SubItems[item.SubItemCount - 1].BackgroundColor);
        }

        frame.Append(' ', viewPort.Bounds.Width - c);
    }

    private void DrawItems()
    {
        int n = 0;

        for (int i = 0; i < viewPort.RowCount; i++) {
            int pos = i + viewPort.CurrentPageIndex;

            if (pos < ItemCount) {
                ListViewItem item = Items[pos];
                DrawItem(item, viewPort.Bounds.Y + n, highlight: pos == viewPort.SelectedIndex);
                n++;
            }
        }

        for (int i = n; i < viewPort.RowCount; i++) {
            frame.MoveTo(viewPort.Bounds.X, viewPort.Bounds.Y + i);
            frame.SetColour(ForegroundColour, BackgroundColour);
            frame.Append(' ', viewPort.Bounds.Width);
        }
    }

    private void DrawScrollIndicators()
    {
        if (!ShowBorder || viewPort.RowCount <= 0) {
            return;
        }

        (int upRow, int downRow) = GetScrollIndicatorRows();

        int x         = X + Width - 1;
        int topRow    = viewPort.Bounds.Y;
        int bottomRow = viewPort.Bounds.Y + viewPort.RowCount - 1;

        // A one-row list has a single indicator cell, which shows ▼ at the top as the full draw does.
        frame.MoveTo(x, topRow);
        SetBorderColour();
        frame.Append(topRow == upRow ? '▲' : topRow == downRow ? '▼' : '│');

        if (bottomRow != topRow) {
            frame.MoveTo(x, bottomRow);
            SetBorderColour();
            frame.Append(bottomRow == downRow ? '▼' : '│');
        }
    }

    public string EmptyListViewText { get; set; } = string.Empty;
    
    public bool EnableRowSelect { get; set; }
    
    public bool EnableScroll { get; set; }

    internal static int FitFooterLabel(string label, int maxWidth, out int visibleWidth)
    {
        int length = TruncateToVisibleWidth(label, maxWidth, out visibleWidth);

        if (length >= label.Length || label.AsSpan(length).IsWhiteSpace()) {
            return length;
        }

        int searched = Math.Min(label.Length, length + FooterItemGap.Length);
        int gap      = label.AsSpan(0, searched).LastIndexOf(FooterItemGap, StringComparison.Ordinal);

        return gap <= 0
            ? length
            : TruncateToVisibleWidth(label[..(gap + 1)], maxWidth, out visibleWidth);
    }

    public bool FollowSelectedItem { get; set; }

    public string FooterText { get; set; } = string.Empty;

    public Color ForegroundHighlightColour { get; set; } = ConsolePalette.Cyan;

    public Color ForegroundHighlightInactiveColour { get; set; } = ConsolePalette.Black;

    internal static string FormatColumnCell(string text, int width, bool rightAligned)
    {
        int contentWidth  = width - 1;
        int contentLength = text.TruncateToTerminalWidth(contentWidth, out int contentDisplayWidth);
        int padding       = contentWidth - contentDisplayWidth;

        return string.Create(contentLength + padding + 1, (text, contentLength, padding, rightAligned),
            static (span, state) =>
        {
            var (txt, len, pad, rightAlign) = state;
            ReadOnlySpan<char> content      = txt.AsSpan(0, len);

            if (rightAlign) {
                span.Slice(0, pad).Fill(' ');
                content.CopyTo(span.Slice(pad));
            }
            else {
                content.CopyTo(span);
                span.Slice(len, pad).Fill(' ');
            }

            span[^1] = ' ';
        });
    }

    private void FrameClear() =>
        frame.Clear();

    private void FrameWrite()
    {
        frame.ResetColour();
        Terminal.Write(frame.AsSpan());
    }

    internal ListViewColumnHeader GetColumnHeaderByIndex(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, columnHeaders.Count, nameof(index));
        
        return columnHeaders[index];
    }

    internal ListViewItem GetItemByIndex(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, nameof(index));
        
        return items[index];
    }

    internal (int UpRow, int DownRow) GetScrollIndicatorRows()
    {
        if (!EnableScroll || viewPort.RowCount <= 0 || ItemCount <= viewPort.RowCount) {
            return (-1, -1);
        }

        int upRow = viewPort.CurrentPageIndex > 0
            ? viewPort.Bounds.Y
            : -1;

        int downRow = viewPort.CurrentPageIndex + viewPort.RowCount < ItemCount
            ? viewPort.Bounds.Y + viewPort.RowCount - 1
            : -1;

        return (upRow, downRow);
    }

    public Color HeaderBackgroundColour { get; set; } = ConsolePalette.Black;
    
    public Color HeaderForegroundColour { get; set; } = ConsolePalette.White;

    public string HeaderHighlightText { get; set; } = string.Empty;

    public string HeaderText { get; set; } = string.Empty;

    internal int IndexOfColumnHeader(ListViewColumnHeader columnHeader)
    {
        for (int i = 0; i < columnHeaders.Count; i++) {
            if (columnHeaders[i] == columnHeader) {
                return i;
            }
        }

        return -1;
    }
    
    internal int IndexOfItem(ListViewItem item)
    {
        for (int i = 0; i < items.Count; i++) {
            if (items[i] == item) {
                return i;
            }
        }

        return -1;
    }

    internal void InsertColumnHeader(int index, ListViewColumnHeader columnHeader)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, nameof(index));
        
        columnHeaders.Insert(index, columnHeader);
    }

    internal void InsertColumnHeaders(ListViewColumnHeader[] columnHeaders) => 
        this.columnHeaders.AddRange(columnHeaders);
    
    internal void InsertItem(int index, ListViewItem item)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, items.Count, nameof(index));

        item.Parent = this;
        items.Insert(index, item);

        if (FollowSelectedItem && viewPort.SelectedIndex >= index) {
            viewPort.SelectedIndex++;
        }

        SelectFirstItemIfUnselected();
    }

    internal void InsertItems(ListViewItem[] items)
    {
        for (int i = 0; i < items.Length; i++) {
            items[i].Parent = this;
        }
        
        this.items.AddRange(items);

        SelectFirstItemIfUnselected();
    }

    private bool IsOnPage(int index) =>
        index >= viewPort.CurrentPageIndex && index < viewPort.CurrentPageIndex + viewPort.RowCount;

    internal int ItemCount => items.Count;

    public ListViewItemCollection Items => itemCollection;

    internal void MoveItem(ListViewItem item, int index)
    {
        ArgumentNullException.ThrowIfNull(item, nameof(item));
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, nameof(index));

        int from = IndexOfItem(item);

        if (from == -1) {
            throw new ArgumentException(null, nameof(item));
        }

        items.RemoveAt(from);
        items.Insert(index, item);

        if (!FollowSelectedItem) {
            return;
        }

        int selected = viewPort.SelectedIndex;

        if (from == selected) {
            viewPort.SelectedIndex = index;
        }
        else if (from < selected && index >= selected) {
            viewPort.SelectedIndex--;
        }
        else if (from > selected && index <= selected) {
            viewPort.SelectedIndex++;
        }
    }

    protected override void OnDraw()
    {
        FrameClear();
        CalculateViewPortBounds();

        if (FollowSelectedItem) {
            ScrollSelectedIntoView();
        }

        if (ShowBorder) {
            DrawBorder();
        }

        if (ShowColumnHeaders) {
            DrawHeader();
        }

        if (Items.Count > 0) {
            DrawItems();
        }
        else {
            DrawEmptyListView();
        }

        FrameWrite();
    }

    protected void OnItemClicked(ListViewItem item) =>
        ItemClicked?.Invoke(this, new ListViewItemEventArgs(item));

    protected void OnItemSelected(ListViewItem item) =>
        ItemSelected?.Invoke(this, new ListViewItemEventArgs(item));

    protected override void OnKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        if (Items.Count == 0) {
            return;
        }

        switch (keyInfo.Key) {
            case ConsoleKey.UpArrow:
            case ConsoleKey.DownArrow:
            case ConsoleKey.PageUp:
            case ConsoleKey.PageDown: {
                if (!EnableScroll) {
                    return;
                }

                int top = TopIndex;

                ScrollSelectedIntoView();
                DoScroll(keyInfo.Key, out bool redrawAllItems);

                if (redrawAllItems || TopIndex != top) {
                    frame.Clear();
                    DrawItems();
                    DrawScrollIndicators();
                    frame.ResetColour();
                    Terminal.Write(frame.AsSpan());
                }
                else {
                    RedrawItem();
                }

                if (SelectedIndex != -1) {
                    OnItemClicked(SelectedItem!);
                }

                handled = true;
                break;
            }
            case ConsoleKey.Enter: {

                if (SelectedIndex != -1) {
                    OnItemSelected(SelectedItem!);
                }

                handled = true;
                break;
            }
            case ConsoleKey.Spacebar: {
                if (!ShowCheckboxes) {
                    return;
                }

                if (SelectedIndex != -1) {
                    SelectItemCheckbox(SelectedItem!);
                    RedrawItem();
                }

                handled = true;
                break;
            }
        }
    }

    protected override void OnResize() => CalculateViewPortBounds();

    private void RedrawItem()
    {
        frame.Clear();

        int selected = viewPort.SelectedIndex;
        int previous = viewPort.PreviousSelectedIndex;

        if (IsOnPage(selected)) {
            DrawItem(
                items[selected],
                viewPort.Bounds.Y + selected - viewPort.CurrentPageIndex,
                highlight: true);
        }

        if (previous != selected && IsOnPage(previous)) {
            DrawItem(
                items[previous],
                viewPort.Bounds.Y + previous - viewPort.CurrentPageIndex,
                highlight: false);
        }

        frame.ResetColour();
        Terminal.Write(frame.AsSpan());
    }
    
    internal void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, nameof(index));
        
        items.RemoveAt(index);

        if (FollowSelectedItem && index < viewPort.SelectedIndex) {
            viewPort.SelectedIndex--;
        }

        int last = items.Count - 1;

        if (viewPort.SelectedIndex > last) {
            viewPort.SelectedIndex = last;
        }

        if (viewPort.PreviousSelectedIndex > last) {
            viewPort.PreviousSelectedIndex = last;
        }
    }

    internal void RemoveItem(ListViewItem item)
    {
        ArgumentNullException.ThrowIfNull(item, nameof(item));
        int index = IndexOfItem(item);
        
        if (index != -1) {
            RemoveAt(index);
        }
    }

    internal void ReplaceItem(int index, ListViewItem item)
    {
        ArgumentNullException.ThrowIfNull(item, nameof(item));
        ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(index));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, nameof(index));

        item.Parent  = this;
        items[index] = item;
    }

    private static bool SameColour(Color left, Color right) => left.ToArgb() == right.ToArgb();

    public void ScrollSelectedIntoView()
    {
        CalculateViewPortBounds();

        if (viewPort.SelectedIndex < 0) {
            return;
        }

        if (viewPort.SelectedIndex < viewPort.CurrentPageIndex) {
            viewPort.CurrentPageIndex = viewPort.SelectedIndex;
        }
        else if (viewPort.RowCount > 0 && viewPort.SelectedIndex >= viewPort.CurrentPageIndex + viewPort.RowCount) {
            viewPort.CurrentPageIndex = viewPort.SelectedIndex - viewPort.RowCount + 1;
        }
    }

    public int SelectedIndex
    {
        get => viewPort.SelectedIndex;
        set {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(value));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, items.Count, nameof(value));

            viewPort.SelectedIndex = value;
        }
    }

    public ListViewItem? SelectedItem =>
        viewPort.SelectedIndex < 0
            ? null
            : items[viewPort.SelectedIndex];

    private void SelectFirstItemIfUnselected()
    {
        if (viewPort.SelectedIndex >= 0 || items.Count == 0) {
            return;
        }

        viewPort.SelectedIndex         = 0;
        viewPort.PreviousSelectedIndex = 0;
    }

    private (Color Foreground, Color Background) SelectionColours() =>
        Focused
            ? (ForegroundHighlightColour, BackgroundHighlightColour)
            : (ForegroundHighlightInactiveColour, BackgroundHighlightInactiveColour);

    private void SelectItemCheckbox(ListViewItem item) => item.Checked = !item.Checked;

    private void SetBorderColour() => frame.SetColour(DisplayBorderColour, BorderBackgroundColour);

    public bool ShowBorder { get; set; }

    public bool ShowCheckboxes { get; set; }

    public bool ShowColumnHeaders { get; set; }

    public int TopIndex
    {
        get => viewPort.CurrentPageIndex;
        set => viewPort.CurrentPageIndex = Math.Max(0, value);
    }

    internal static int TruncateToVisibleWidth(string text, int maxWidth, out int visibleWidth)
    {
        int index = 0;
        visibleWidth = 0;

        while (index < text.Length) {
            if (text[index] == AnsiEscape) {
                int end = index + 1;

                if (end < text.Length && text[end] == '[') {
                    end++;

                    while (end < text.Length && text[end] is < '@' or > '~') {
                        end++;
                    }
                }

                index = Math.Min(end + 1, text.Length);
                continue;
            }

            int next = text.IndexOf(AnsiEscape, index);

            if (next < 0) {
                next = text.Length;
            }

            int taken = text
                .AsSpan(index, next - index)
                .TruncateToTerminalWidth(maxWidth - visibleWidth, out int width);
            
            visibleWidth += width;
            index        += taken;

            if (index < next) {
                break;
            }
        }

        return index;
    }

    internal static bool TryGetMetreCells(string text, int width, out int cells)
    {
        cells = 0;

        bool isNumber = double.TryParse(
            text,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double percentage);

        if (!isNumber || !double.IsFinite(percentage)) {
            return false;
        }

        double filled = Math.Clamp(percentage, 0.0, 100.0) / 100.0 * width;
        cells         = (int)Math.Round(filled, MidpointRounding.AwayFromZero);

        // Any load shows a cell.
        if (filled > 0.0 && cells == 0) {
            cells = 1;
        }

        return true;
    }
}
