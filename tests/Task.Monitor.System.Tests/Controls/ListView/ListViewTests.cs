using System.Drawing;
using System.Text.RegularExpressions;
using Moq;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Controls.Chart;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.Tests.Common;
using ListViewControl = Task.Monitor.System.Controls.ListView.ListView;
namespace Task.Monitor.System.Tests.Controls.ListView;

public sealed class ListViewTests
{
    private readonly RecordingTerminal terminal = new();

    private static readonly Regex ansiEscape   = new(@"\x1b\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
    private static readonly Regex moveToEscape = new(@"\x1b\[\d+;\d+H", RegexOptions.Compiled);

    private const char Esc = (char)27;

    private const int MetreColumnWidth = 11;

    private static readonly Color rowBackground  = ConsolePalette.Black;
    private static readonly Color rowForeground  = ConsolePalette.White;
    private static readonly Color cellBackground = ConsolePalette.Red;
    private static readonly Color cellForeground = ConsolePalette.Yellow;

    // Not palette colours, which are sent as indexes.
    private static readonly Color metreBackground = Color.FromArgb(10, 20, 30);
    private static readonly Color metreForeground = Color.FromArgb(40, 50, 60);

    private const string Up   = "▲";
    private const string Down = "▼";

    [Fact]
    public void ListView_Canary_Test() =>
        Assert.Equal(38, CanaryTestHelper.GetPropertyCount<ListViewControl>());

    [Fact]
    public void Adding_Items_Keeps_The_Current_Selection()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.SelectedIndex   = 1;

        listView.Items.Add(new ListViewItem("Item 2"));

        Assert.Equal(1, listView.SelectedIndex);
    }

    [Fact]
    public void Adding_Items_To_An_Empty_List_Selects_The_First_Row()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item0       = new("Item 0");

        listView.Items.AddRange(item0, new ListViewItem("Item 1"));

        Assert.Equal(0, listView.SelectedIndex);
        Assert.Same(item0, listView.SelectedItem);
    }

    [Theory]
    [InlineData("Gathering…")]
    [InlineData("Raccolta delle informazioni di sistema…")]
    public void An_Empty_Lists_Message_Is_Centred_And_Cut_Inside_The_Border(string message)
    {
        const int x = 30, y = 2, width = 24, height = 6;

        // Colours outside the 16-colour palette, so the output is 24-bit codes AnsiScreen reads.
        ListViewControl listView = new(terminal) {
            BackgroundColour       = Color.FromArgb(10, 20, 30),
            BorderBackgroundColour = Color.FromArgb(10, 20, 30),
            BorderForegroundColour = Color.FromArgb(200, 210, 220),
            EmptyListViewText      = message,
            ForegroundColour       = Color.FromArgb(200, 210, 220),
            Height                 = height,
            ShowBorder             = true,
            ShowColumnHeaders      = false,
            Visible                = true,
            Width                  = width,
            X                      = x,
            Y                      = y
        };

        listView.ColumnHeaders.Add(new ListViewColumnHeader("NAME"));
        listView.Draw();

        AnsiScreen screen  = new(terminal.Output);
        int        inner   = width - 2;
        string     shown   = message.Length > inner ? message[..inner] : message;
        int        start   = x + 1 + (inner - shown.Length) / 2;
        int        row     = y + height / 2;
        string     written = string.Concat(Enumerable.Range(start, shown.Length).Select(column => screen[column, row].Glyph));

        Assert.Equal(shown, written);
        Assert.Equal('│', screen[x + width - 1, row].Glyph);
        Assert.Equal(message, listView.EmptyListViewText);
    }

    public static TheoryData<ConsoleKeyInfo, int> ArrowKeyNoScrollData()
        => new()
        {
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow),   0 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow),   1 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), 0 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), 1 },
        };

    public static TheoryData<ConsoleKeyInfo, int, int> ArrowKeyScrollData()
        => new()
        {
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow),   0, 0 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow),   1, 0 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow),   4, 3 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), 0, 1 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), 1, 2 },
            { ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), 4, 4 },
        };

    [Theory]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.UpArrow)]
    public void Arrow_Keys_Bring_An_Out_Of_View_Selection_Back_Into_View(ConsoleKey key)
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        // A caller that rebuilt the items and restored only the selection leaves it below the page.
        listView.SelectedIndex = 9;

        terminal.Reset();
        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);

        Assert.InRange(listView.SelectedIndex, listView.TopIndex, listView.TopIndex + 7);
        Assert.All(WrittenRows(terminal.Output), row => Assert.InRange(row, listView.Y + 1, listView.Y + listView.Height - 2));
    }

    [Fact]
    public void A_Headerless_List_Uses_Every_Row_Inside_The_Border()
    {
        ListViewControl listView = BuildOverflowingListView(terminal, itemCount: 8);
        listView.Height = 3;
        listView.Draw();

        Assert.Contains("Item 0", terminal.Output);

        terminal.Reset();
        listView.Height = 10;
        listView.Draw();

        Assert.Contains("Item 7", terminal.Output);
    }

    [Fact]
    public void A_One_Row_List_Shows_The_Down_Indicator_After_Paging_Back_To_The_Top()
    {
        ListViewControl listView = new(terminal) {
            Width             = 20,
            Height            = 3,
            ShowColumnHeaders = false
        };

        listView.ColumnHeaders.Add(new ListViewColumnHeader(string.Empty) { Width = 18 });

        for (int i = 0; i < 3; i++) {
            listView.Items.Add(new ListViewItem($"Item {i}"));
        }

        listView.Draw();

        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);

        terminal.Reset();
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow), ref handled);

        Assert.Equal(0, listView.TopIndex);
        Assert.Contains(Down, terminal.Output);
        Assert.DoesNotContain(Up, terminal.Output);
    }

    private static string Bg(Color c) => ConsolePalette.BackgroundSgr(c);

    [Fact]
    public void BorderBackgroundColour_Follows_BackgroundColour_Until_Set()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);

        listView.BackgroundColour = ConsolePalette.DarkGreen;
        Assert.Equal(ConsolePalette.DarkGreen, listView.BorderBackgroundColour);

        listView.BorderBackgroundColour = ConsolePalette.DarkBlue;
        listView.BackgroundColour       = ConsolePalette.DarkRed;
        Assert.Equal(ConsolePalette.DarkBlue, listView.BorderBackgroundColour);
    }

    [Fact]
    public void BorderColour_Is_An_Alias_For_BorderForegroundColour()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);

        listView.BorderForegroundColour = ConsolePalette.Magenta;
        Assert.Equal(ConsolePalette.Magenta, listView.BorderColour);

        listView.BorderColour = ConsolePalette.Yellow;
        Assert.Equal(ConsolePalette.Yellow, listView.BorderForegroundColour);
    }

    private static ListViewControl BuildColourfulListView(
        RecordingTerminal terminal,
        bool              checkboxes = false)
    {
        ListViewControl listView = new(terminal) {
            Width             = 40,
            Height            = 10,
            X                 = 0,
            Y                 = 0,
            BackgroundColour  = rowBackground,
            ForegroundColour  = rowForeground,
            ShowBorder        = false,
            ShowColumnHeaders = false,
            ShowCheckboxes    = checkboxes
        };

        listView.ColumnHeaders.AddRange(new[] {
            new ListViewColumnHeader("A") { Width = 10 },
            new ListViewColumnHeader("B") { Width = 10 }
        });

        listView.Items.AddRange(new[] {
            new ListViewItem(new[] { "plain", "hot" }),
            new ListViewItem(new[] { "other", "cool" })
        });

        return listView;
    }

    private ListViewControl BuildMetreListView(MetreControlStyle style, params string[] cells)
    {
        ListViewControl listView = new(terminal) {
            Width             = cells.Length * MetreColumnWidth + 2,
            Height            = 3,
            BackgroundColour  = rowBackground,
            ForegroundColour  = rowForeground,
            EnableRowSelect   = false,
            ShowBorder        = false,
            ShowColumnHeaders = false
        };

        foreach (string _ in cells) {
            listView.ColumnHeaders.Add(new ListViewColumnHeader(string.Empty) {
                ColumnStyle = ListViewColumnStyle.Metre,
                MetreStyle  = style,
                Width       = MetreColumnWidth
            });
        }

        listView.Items.Add(new ListViewItem(cells, metreBackground, metreForeground));

        return listView;
    }

    private static ListViewControl BuildOverflowingListView(
        RecordingTerminal terminal,
        int               itemCount    = 10,
        bool              showBorder   = true,
        bool              enableScroll = true)
    {
        ListViewControl listView = new(terminal) {
            Width             = 40,
            Height            = 10,
            X                 = 0,
            Y                 = 0,
            ShowBorder        = showBorder,
            ShowColumnHeaders = false,
            EnableScroll      = enableScroll
        };

        listView.ColumnHeaders.Add(new ListViewColumnHeader(string.Empty) { Width = 38 });

        for (int i = 0; i < itemCount; i++) {
            listView.Items.Add(new ListViewItem($"Item {i}"));
        }

        return listView;
    }

    private static string CellText(AnsiScreen screen, int column) =>
        string.Concat(Enumerable.Range(column * MetreColumnWidth, MetreColumnWidth - 1).Select(x => screen[x, 0].Glyph));

    [Fact]
    public void Checkbox_Gutter_Follows_The_Selection_Highlight()
    {
        ListViewControl listView = BuildColourfulListView(terminal, checkboxes: true);

        listView.Items[0].SubItems[0].BackgroundColor = cellBackground;
        listView.Items[0].SubItems[1].BackgroundColor = cellBackground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        Assert.Contains(Bg(ConsolePalette.Gray), row);
        Assert.Contains(Bg(cellBackground), row);
    }

    [Fact]
    public void ClearColumnHeaders_Removes_All_Headers_From_List()
    {
        ListViewControl listView = GetDefaultListView();
        listView.ColumnHeaders.Add(new ListViewColumnHeader("Header 0"));
        listView.ColumnHeaders.Add(new ListViewColumnHeader("Header 1"));
        listView.ClearColumnHeaders();

        Assert.Equal(0, listView.ColumnHeaderCount);
    }

    [Fact]
    public void Clearing_The_Items_Leaves_No_Selection()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.SelectedIndex   = 1;

        listView.Items.Clear();

        Assert.Equal(-1, listView.SelectedIndex);
        Assert.Null(listView.SelectedItem);
    }

    [Fact]
    public void Clears_The_Up_Indicator_After_Paging_Back_To_The_Top()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw(); 

        bool handled = false;

        for (int i = 0; i < 9; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageUp), ref handled);
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageUp), ref handled);

        terminal.Reset();
        listView.Draw();
        string output = terminal.Output;

        Assert.DoesNotContain(Up, output);
        Assert.Contains(Down, output);
    }

    [Fact]
    public void ColumnHeaders_Add_Should_Update_ColumnHeader_Count()
    {
        ListViewControl listView = GetDefaultListView();
        listView.ColumnHeaders.Add(new ListViewColumnHeader("Header 0"));
        listView.ColumnHeaders.Add(new ListViewColumnHeader("Header 1"));

        Assert.Equal(2, listView.ColumnHeaderCount);
    }

    private static ListViewControl CreatePopulatedListView(RecordingTerminal terminal)
    {
        ListViewControl listView = new(terminal) {
            Width  = 80,
            Height = 24,
            X      = 0,
            Y      = 0
        };

        listView.ColumnHeaders.AddRange(new[] {
            new ListViewColumnHeader("Header 0") { Width = 16 },
            new ListViewColumnHeader("Header 1") { Width = 32 }
        });

        listView.Items.AddRange(new[] {
            new ListViewItem("Item 0"),
            new ListViewItem("Item 1")
        });

        listView.Items[0].SubItems.Add(new ListViewSubItem(listView.Items[0], "0 SubItem1"));
        listView.Items[1].SubItems.Add(new ListViewSubItem(listView.Items[1], "1 SubItem1"));

        return listView;
    }

    [Fact]
    public void Draw_Keeps_A_Row_At_The_Configured_Width_When_A_Column_Has_Wide_Characters()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.ShowBorder = false;

        listView.Items[0].SubItems[0].Text = "TODO: <公司名稱>";
        listView.Draw();

        string[] rowSegments = moveToEscape.Split(terminal.Output);
        string row           = Assert.Single(rowSegments, segment => segment.Contains("TODO:"));
        string visibleRow    = ansiEscape.Replace(row, string.Empty);

        Assert.Equal(listView.Width, visibleRow.TerminalWidth());
    }

    [Fact]
    public void Draw_Leaves_The_Scroll_Alone_When_Not_Following()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        listView.Items.Move(listView.Items[0], 9);
        listView.Draw();

        Assert.Equal(0, listView.SelectedIndex);
        Assert.Equal("Item 1", listView.SelectedItem!.Text);
        Assert.Equal(0, listView.TopIndex);
    }

    [Fact]
    public void Draw_Scrolls_A_Followed_Item_Back_Into_View()
    {
        ListViewControl listView    = BuildOverflowingListView(terminal);
        listView.FollowSelectedItem = true;
        listView.Draw();

        listView.Items.Move(listView.Items[0], 9);

        terminal.Reset();
        listView.Draw();

        // Eight rows fit, so the last page starts at the third item.
        Assert.Equal(9, listView.SelectedIndex);
        Assert.Equal(2, listView.TopIndex);
        Assert.Contains("Item 0", terminal.Output);
    }

    private static string Fg(Color c) => ConsolePalette.ForegroundSgr(c);

    [Fact]
    public void FormatColumnCell_Fits_Ascii_Text_Exactly_In_The_Column_Width()
    {
        string cell = ListViewControl.FormatColumnCell("Header 0", 16, rightAligned: false);

        Assert.Equal(16, cell.TerminalWidth());
        Assert.StartsWith("Header 0", cell);
    }

    [Fact]
    public void FormatColumnCell_Fits_Wide_Character_Text_In_The_Column_Width()
    {
        string cell = ListViewControl.FormatColumnCell("TODO: <公司名稱>", 24, rightAligned: false);

        Assert.Equal(24, cell.TerminalWidth());
    }

    [Fact]
    public void FormatColumnCell_Right_Aligns_Wide_Character_Text_Within_The_Column_Width()
    {
        string cell = ListViewControl.FormatColumnCell("公司", 10, rightAligned: true);

        Assert.Equal(10, cell.TerminalWidth());
        Assert.EndsWith("公司 ", cell);
    }

    [Fact]
    public void FormatColumnCell_Truncates_Wide_Character_Text_That_Does_Not_Fit()
    {
        string cell = ListViewControl.FormatColumnCell("公司名稱公司名稱公司名稱", 10, rightAligned: false);

        Assert.Equal(10, cell.TerminalWidth());
    }

    private ListViewControl GetDefaultListView()
    {
        ListViewControl listView = new(terminal) {
            Width  = 80,
            Height = 24,
            X      = 0,
            Y      = 0
        };
 
        return listView;
    }

    [Fact]
    public void Get_Item_By_Index_Should_Return_Item()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item0       = new("Item 0");
        ListViewItem item1       = new("Item 1");
        listView.Items.Add(item0);
        listView.Items.Add(item1);
        ListViewItem result = listView.GetItemByIndex(1);
        
        Assert.Same(item1, result);
    }

    [Fact]
    public void Get_Item_By_Index_Throws_ArgumentOutOfRangeException_For_Invalid_Index()
    {
        ListViewControl listView = GetDefaultListView();
        listView.Items.Add(new ListViewItem("Item 0"));
        
        Assert.Throws<ArgumentOutOfRangeException>(() => listView.GetItemByIndex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => listView.GetItemByIndex(1));
    }

    [Fact]
    public void Inserting_Above_The_Selection_Follows_The_Item_When_Following()
    {
        ListViewControl listView    = CreatePopulatedListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 1;
        ListViewItem followed       = listView.Items[1];

        listView.Items.InsertAt(0, new ListViewItem("New 0"));
        listView.Items.InsertAt(2, new ListViewItem("New 1"));
        listView.Items.Add(new ListViewItem("New 2"));

        Assert.Equal(3, listView.SelectedIndex);
        Assert.Same(followed, listView.SelectedItem);
    }

    [Fact]
    public void Inserting_Above_The_Selection_Keeps_The_Row_When_Not_Following()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.SelectedIndex   = 1;

        listView.Items.InsertAt(0, new ListViewItem("New 0"));

        Assert.Equal(1, listView.SelectedIndex);
        Assert.Equal("Item 0", listView.SelectedItem!.Text);
    }

    [Fact]
    public void Inserting_Into_An_Empty_List_Selects_The_First_Row()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item        = new("Item 0");

        listView.Items.InsertAt(0, item);

        Assert.Equal(0, listView.SelectedIndex);
        Assert.Same(item, listView.SelectedItem);
    }

    [Fact]
    public void InsertItem_Inserts_At_Correct_Index()
    {
        ListViewControl listView = GetDefaultListView();
        listView.Items.Add(new ListViewItem("Item 0"));
        listView.Items.Add(new ListViewItem("Item 2"));
        ListViewItem newItem = new("Item 1");
        listView.InsertItem(1, newItem);

        Assert.Equal(3, listView.ItemCount);
        Assert.Same(newItem, listView.GetItemByIndex(1));
    }

    [Fact]
    public void Item_Add_Should_Update_Item_Count()
    {
        ListViewControl listView = GetDefaultListView();

        Assert.Equal(0, listView.ItemCount);
        
        listView.Items.Add(new ListViewItem("Item 0"));
        
        Assert.Equal(1, listView.ItemCount);
    }
    
    [Fact]
    public void Item_Remove_Should_Update_Item_Count()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item        = new("Item 0");
        listView.Items.Add(item);
        
        Assert.Equal(1, listView.ItemCount);
        
        listView.Items.Remove(item);
        
        Assert.Equal(0, listView.ItemCount);
    }

    [Fact]
    public void Metre_Columns_Can_Have_Different_Styles()
    {
        ListViewControl listView = BuildMetreListView(MetreControlStyle.Dots, "20", "100");
        listView.ColumnHeaders[1].MetreStyle = MetreControlStyle.Bars;
        listView.Draw();

        AnsiScreen screen = new(terminal.Output);

        Assert.Equal("⣿⣿        ", CellText(screen, column: 0));
        Assert.Equal("||||||||||", CellText(screen, column: 1));
    }

    [Theory]
    [InlineData(MetreControlStyle.Dots,   "⣿⣿⣿⣿      ")]
    [InlineData(MetreControlStyle.Bars,   "||||      ")]
    [InlineData(MetreControlStyle.Blocks, "          ")]
    public void Metre_Column_Fills_Its_Share_Of_The_Width_In_Its_Style(MetreControlStyle style, string expected)
    {
        ListViewControl listView = BuildMetreListView(style, "40", "40");
        listView.ColumnHeaders[1].ColumnStyle = ListViewColumnStyle.Text;
        listView.Draw();

        AnsiScreen screen = new(terminal.Output);

        Assert.Equal(expected,     CellText(screen, column: 0));
        Assert.Equal("40        ", CellText(screen, column: 1));

        // Blocks are spaces on the bar's colour. The other styles are characters in it.
        Color filledBackground = style == MetreControlStyle.Blocks ? metreForeground : metreBackground;

        for (int x = 0; x < MetreColumnWidth; x++) {
            Assert.Equal(AnsiScreen.Key(x < 4 ? filledBackground : metreBackground), screen[x, 0].Background);
        }

        Assert.Equal(AnsiScreen.Key(metreForeground), screen[0, 0].Foreground);
    }

    [Fact]
    public void Metre_Column_Writes_Text_That_Is_Not_A_Number()
    {
        ListViewControl listView = BuildMetreListView(MetreControlStyle.Bars, "N/A", string.Empty);
        listView.Draw();

        AnsiScreen screen = new(terminal.Output);

        Assert.Equal("N/A       ", CellText(screen, column: 0));
        Assert.Equal("          ", CellText(screen, column: 1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 2)]
    [InlineData(0, 5)]
    [InlineData(4, 2)]
    [InlineData(6, 0)]
    [InlineData(6, 4)]
    public void Moving_Another_Item_Keeps_The_Followed_Item_Selected(int from, int to)
    {
        ListViewControl listView    = BuildOverflowingListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 2;
        ListViewItem followed       = listView.Items[2];

        listView.Items.Move(listView.Items[from], to);

        Assert.Same(followed, listView.SelectedItem);
    }

    [Fact]
    public void Moving_The_Selected_Item_Moves_The_Selection_When_Following()
    {
        ListViewControl listView    = BuildOverflowingListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 2;
        ListViewItem followed       = listView.Items[2];

        listView.Items.Move(followed, 7);

        Assert.Equal(7, listView.SelectedIndex);
        Assert.Same(followed, listView.SelectedItem);
    }

        [Fact]
    public void OnDraw_Blits_The_Frame_With_A_Single_Span_Write()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();

        // Confirm double buffering is used. 
        Assert.Equal(1, terminal.WriteSpanCalls);
        Assert.Equal(0, terminal.WriteCharCalls);
        Assert.Equal(0, terminal.WriteStringCalls);
    }

    [Fact]
    public void OnDraw_Centres_A_Coloured_Footer_By_Its_Visible_Width()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.FooterText = Fg(ConsolePalette.Cyan) + "k" + Fg(ConsolePalette.White) + " Kill";

        listView.Draw();

        Assert.Equal("╰" + new string('─', 35) + " k Kill " + new string('─', 35) + "╯", VisibleBottomBorder());
    }

    [Fact]
    public void OnDraw_Does_Not_Render_The_Header_In_Bold()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();

        Assert.DoesNotContain(Esc + "[1m", terminal.Output);
    }

    [Fact]
    public void OnDraw_Does_Not_Use_The_Console_Colour_Or_Cursor_Apis()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();

        // Confirm double buffering is used. 
        Assert.Equal(0, terminal.SetCursorPositionCalls);
        Assert.Equal(0, terminal.ForegroundColorSets);
        Assert.Equal(0, terminal.BackgroundColorSets);
    }

    [Fact]
    public void OnDraw_Drops_The_Footer_Hot_Keys_That_Do_Not_Fit()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Width      = 20;
        listView.FooterText =
            Fg(ConsolePalette.Cyan) + "s" + Fg(ConsolePalette.White) + " Sortieren" + ListViewControl.FooterItemGap +
            Fg(ConsolePalette.Cyan) + "k" + Fg(ConsolePalette.White) + " Beenden";

        listView.Draw();

        Assert.Equal("╰──" + " s Sortieren " + "───╯", VisibleBottomBorder());
    }

    [Fact]
    public void OnDraw_Emits_The_Header_Cursor_Move_Header_Colour_And_Trailing_Reset()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();

        string output = terminal.Output;

        // The header is rendered one row above the scrollable region, at the top-left cell.
        Assert.Contains(Esc + "[1;1H", output);
        Assert.Contains(Fg(listView.HeaderForegroundColour), output);
        Assert.Contains(Bg(listView.HeaderBackgroundColour), output);
        Assert.EndsWith(AnsiConsoleStringExtensions.Reset, output);
    }

    [Fact]
    public void OnDraw_Highlights_The_Selected_Row()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();
        
        string output = terminal.Output;
        
        Assert.Contains(Fg(ConsolePalette.Black), output);
        Assert.Contains(Bg(ConsolePalette.Gray), output);
    }

    [Fact]
    public void OnDraw_Keeps_Every_Footer_Hot_Key_That_Fits_Without_Its_Padding()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Width      = 20;
        listView.FooterText =
            Fg(ConsolePalette.Cyan) + "s" + Fg(ConsolePalette.White) + " Sort" + ListViewControl.FooterItemGap +
            Fg(ConsolePalette.Cyan) + "k" + Fg(ConsolePalette.White) + " Ending";

        listView.Draw();

        Assert.Equal("╰ s Sort   k Ending╯", VisibleBottomBorder());
    }

    [Fact]
    public void OnDraw_Omits_The_Border_When_ShowBorder_Is_False()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.ShowBorder = false;
        listView.HeaderText = "Processes";
        listView.FooterText = "2 items";
        listView.Draw();

        string output = terminal.Output;

        Assert.DoesNotContain("╭", output);
        Assert.DoesNotContain("Processes", output);
        Assert.DoesNotContain("2 items", output);
    }

    [Fact]
    public void OnDraw_Paints_The_Border_With_The_Border_Colours_And_The_Rows_With_The_List_Colours()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.HeaderText             = "TITLE";
        listView.FooterText             = "FOOT";
        listView.BackgroundColour       = ConsolePalette.Black;
        listView.ForegroundColour       = ConsolePalette.White;
        listView.BorderForegroundColour = ConsolePalette.Magenta;
        listView.BorderBackgroundColour = ConsolePalette.DarkBlue;

        listView.Draw();

        string output = terminal.Output;
        string border = Bg(ConsolePalette.DarkBlue) + Fg(ConsolePalette.Magenta);

        Assert.Contains(border + "╭", output);

        // Header and footer labels sit on the border line: list foreground on the border background.
        string label = Bg(ConsolePalette.DarkBlue) + Fg(ConsolePalette.White);
        Assert.Contains(label + " TITLE ", output);
        Assert.Contains(label + " FOOT ", output);

        // ...and the border colours are restored straight after each label.
        Assert.Contains(" TITLE " + border + "─", output);
        Assert.Contains(" FOOT " + border + "─", output);

        // The rows keep the list's own background.
        Assert.Contains(Bg(ConsolePalette.Black), output);
    }

    [Fact]
    public void OnDraw_Paints_The_Header_Highlight_Text_In_The_Highlight_Colours_Before_The_Header_Text()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.HeaderHighlightText       = "Frozen";
        listView.HeaderText                = "TITLE";
        listView.ForegroundColour          = ConsolePalette.White;
        listView.BorderBackgroundColour    = ConsolePalette.DarkBlue;
        listView.ForegroundHighlightColour = ConsolePalette.Black;
        listView.BackgroundHighlightColour = ConsolePalette.Cyan;

        listView.Draw();

        string output = terminal.Output;
        string label  = Bg(ConsolePalette.DarkBlue) + Fg(ConsolePalette.White);

        Assert.Contains(Bg(ConsolePalette.Cyan) + Fg(ConsolePalette.Black) + " Frozen " + label + " TITLE ", output);
    }

    [Fact]
    public void OnDraw_Renders_The_Border_With_Header_And_Footer_Text()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.ShowBorder   = true;
        listView.BorderColour = ConsolePalette.Red;
        listView.HeaderText   = "Processes";
        listView.FooterText   = "2 items";
        listView.Draw();

        string output = terminal.Output;

        Assert.Contains(Fg(ConsolePalette.Red), output);
        Assert.Contains("╭", output);
        Assert.Contains("╯", output);

        Assert.Contains("Processes", output);
        Assert.Contains("2 items", output);
    }

    [Fact]
    public void OnDraw_Restores_The_Border_Colour_After_A_Coloured_Footer()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.ForegroundColour       = ConsolePalette.White;
        listView.BorderForegroundColour = ConsolePalette.White;
        listView.BorderBackgroundColour = ConsolePalette.DarkBlue;
        listView.FooterText             = Fg(ConsolePalette.Cyan) + "k";

        listView.Draw();

        string border = Bg(ConsolePalette.DarkBlue) + Fg(ConsolePalette.White);
        Assert.Contains("k " + AnsiConsoleStringExtensions.Reset + border + "─", terminal.Output);
    }

    [Fact]
    public void OnDraw_Truncates_A_Coloured_Footer_By_Its_Visible_Width()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Width      = 12;
        listView.FooterText = Fg(ConsolePalette.Cyan) + "abcdef" + Fg(ConsolePalette.White) + "ghijkl";

        listView.Draw();

        Assert.Equal("╰ abcdefghi╯", VisibleBottomBorder());
    }

    [Fact]
    public void OnKeyPressed_Should_Return_False_With_No_Items()
    {
        ListViewControl listView = GetDefaultListView();
        bool handled             = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.A), ref handled);
        
        Assert.False(handled);
    }

    [Fact]
    public void Paints_The_Indicator_Cell_Exactly_Once_Per_Full_Draw()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        string output = terminal.Output;
        Assert.Contains(Down, output);

        string move    = $"{Esc}[8;40H";
        int firstIndex = output.IndexOf(move, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, "expected the down-arrow cell to be addressed");

        int secondIndex = output.IndexOf(move, firstIndex + 1, StringComparison.Ordinal);
        Assert.Equal(-1, secondIndex);
    }

    [Fact]
    public void Removing_Above_The_Selection_Follows_The_Item_When_Following()
    {
        ListViewControl listView    = BuildOverflowingListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 5;
        ListViewItem followed       = listView.Items[5];

        listView.Items.RemoveAt(0);
        listView.Items.RemoveAt(7);

        Assert.Equal(4, listView.SelectedIndex);
        Assert.Same(followed, listView.SelectedItem);
    }

    [Fact]
    public void Removing_The_Followed_Item_Selects_The_Row_That_Takes_Its_Place()
    {
        ListViewControl listView    = BuildOverflowingListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 5;

        listView.Items.RemoveAt(5);

        Assert.Equal(5, listView.SelectedIndex);
        Assert.Equal("Item 6", listView.SelectedItem!.Text);
    }

    [Fact]
    public void Removing_The_Only_Item_Leaves_No_Selection()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item        = new("Item 0");
        listView.Items.Add(item);

        listView.Items.Remove(item);

        Assert.Equal(-1, listView.SelectedIndex);
        Assert.Null(listView.SelectedItem);
    }

    [Fact]
    public void Removing_The_Selected_Last_Row_Selects_The_Row_Above()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.SelectedIndex   = 1;

        listView.Items.RemoveAt(1);

        Assert.Equal(0, listView.SelectedIndex);
        Assert.Same(listView.Items[0], listView.SelectedItem);
    }

    [Fact]
    public void Replacing_The_Selected_Item_Keeps_The_Row_When_Following()
    {
        ListViewControl listView    = CreatePopulatedListView(terminal);
        listView.FollowSelectedItem = true;
        listView.SelectedIndex      = 1;
        ListViewItem replacement    = new("Replacement");

        listView.Items[1] = replacement;

        Assert.Equal(1, listView.SelectedIndex);
        Assert.Same(replacement, listView.SelectedItem);
    }

    private static string RowSegment(string output, int screenRow)
    {
        int start = output.IndexOf($"{Esc}[{screenRow + 1};", StringComparison.Ordinal);
        Assert.True(start >= 0, $"row {screenRow} not found in output");

        int next = output.IndexOf($"{Esc}[{screenRow + 2};", start, StringComparison.Ordinal);
        return next >= 0 ? output[start..next] : output[start..];
    }

    [Fact]
    public void Scrolling_A_Borderless_Headerless_List_Never_Writes_Above_It()
    {
        ListViewControl listView = BuildOverflowingListView(terminal, itemCount: 12, showBorder: false);
        listView.Y = 3;
        listView.Draw();

        terminal.Reset();
        bool handled = false;

        for (int i = 0; i < 11; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        Assert.Equal(2, listView.TopIndex);
        Assert.All(WrittenRows(terminal.Output), row => Assert.InRange(row, listView.Y, listView.Y + listView.Height - 1));
    }

    // The scroll fast path once painted the column header over the top border of a headerless list.
    [Theory]
    [InlineData(ConsoleKey.DownArrow, 0, 9)]
    [InlineData(ConsoleKey.UpArrow,   9, 9)]
    [InlineData(ConsoleKey.PageDown,  0, 1)]
    [InlineData(ConsoleKey.PageUp,    9, 1)]
    public void Scrolling_A_Headerless_List_Leaves_The_Top_Border_Alone(ConsoleKey key, int startIndex, int presses)
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.HeaderBackgroundColour = ConsolePalette.Green;
        listView.SelectedIndex          = startIndex;
        listView.ScrollSelectedIntoView();
        listView.Draw();

        AnsiScreen drawn = new(terminal.Output);
        int        top   = listView.TopIndex;

        bool handled = false;

        for (int i = 0; i < presses; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);
        }

        Assert.NotEqual(top, listView.TopIndex);

        AnsiScreen scrolled = new(terminal.Output);

        for (int x = 0; x < listView.Width; x++) {
            Assert.Equal(drawn[x, 0], scrolled[x, 0]);
        }
    }

    [Fact]
    public void Scrolling_A_List_With_Headers_Keeps_The_Header_Row()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.ShowColumnHeaders     = true;
        listView.ColumnHeaders[0].Text = "NAME";
        listView.Draw();

        bool handled = false;

        for (int i = 0; i < 9; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        Assert.Equal(3, listView.TopIndex);

        AnsiScreen screen = new(terminal.Output);
        string     header = string.Concat(Enumerable.Range(1, 4).Select(x => screen[x, 1].Glyph));

        Assert.Equal("NAME", header);
    }

    // A key that cannot move the selection once repainted a stale previous row outside the page.
    [Fact]
    public void Scrolling_Past_Either_End_Writes_Only_Inside_The_List_Rows()
    {
        ListViewControl listView   = BuildOverflowingListView(terminal, itemCount: 15);
        listView.ShowColumnHeaders = true;
        listView.Y                 = 3;
        listView.Draw();

        ConsoleKey[] keys = [
            ConsoleKey.PageDown,
            ConsoleKey.PageDown,
            ConsoleKey.PageDown,
            ConsoleKey.DownArrow,
            ConsoleKey.PageUp,
            ConsoleKey.PageUp,
            ConsoleKey.PageUp,
            ConsoleKey.UpArrow
        ];

        bool handled = false;

        foreach (ConsoleKey key in keys) {
            terminal.Reset();
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);

            Assert.All(WrittenRows(terminal.Output), row => Assert.InRange(row, listView.Y + 2, listView.Y + listView.Height - 2));
        }
    }

    [Fact]
    public void Scrolling_Past_The_First_Row_Keeps_The_Bottom_Border()
    {
        ListViewControl listView   = BuildOverflowingListView(terminal, itemCount: 15);
        listView.ShowColumnHeaders = true;
        listView.Draw();

        bool handled = false;

        // From row 7 of 7 visible rows, PageUp lands on row 0 and leaves row 7 just below the page.
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageDown), ref handled);
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageUp), ref handled);
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageUp), ref handled);

        Assert.Equal(0, listView.SelectedIndex);

        AnsiScreen screen = new(terminal.Output);
        int        bottom = listView.Height - 1;

        Assert.Equal('╰', screen[0, bottom].Glyph);
        Assert.All(Enumerable.Range(1, listView.Width - 2), x => Assert.Equal('─', screen[x, bottom].Glyph));
        Assert.Equal('╯', screen[listView.Width - 1, bottom].Glyph);
    }

    [Fact]
    public void Scrolling_Past_The_Last_Row_After_A_Rebuild_Keeps_The_Header_Row()
    {
        ListViewControl listView       = BuildOverflowingListView(terminal, itemCount: 8);
        listView.ShowColumnHeaders     = true;
        listView.ColumnHeaders[0].Text = "NAME";
        listView.Draw();

        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageDown), ref handled);

        // A caller that rebuilds the items and restores the row leaves the previous row at 0, above the page.
        int top      = listView.TopIndex;
        int selected = listView.SelectedIndex;

        listView.Items.Clear();

        for (int i = 0; i < 8; i++) {
            listView.Items.Add(new ListViewItem($"Item {i}"));
        }

        listView.TopIndex      = top;
        listView.SelectedIndex = selected;
        listView.ScrollSelectedIntoView();
        listView.Draw();

        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);

        Assert.Equal(1, listView.TopIndex);

        AnsiScreen screen = new(terminal.Output);
        string     header = string.Concat(Enumerable.Range(1, 4).Select(x => screen[x, 1].Glyph));

        Assert.Equal("NAME", header);
    }

    [Theory]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.PageDown)]
    public void Scrolling_Past_The_Last_Row_Keeps_The_Header_Row(ConsoleKey key)
    {
        ListViewControl listView       = BuildOverflowingListView(terminal, itemCount: 15);
        listView.ShowColumnHeaders     = true;
        listView.ColumnHeaders[0].Text = "NAME";
        listView.Draw();

        bool handled = false;

        // Two pages of 7 rows land on row 14 from row 7, which leaves row 7 just above the page.
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageDown), ref handled);
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.PageDown), ref handled);

        Assert.Equal(14, listView.SelectedIndex);
        Assert.Equal(8, listView.TopIndex);

        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);

        for (int i = 0; i < 14; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.UpArrow), ref handled);
        }

        AnsiScreen screen = new(terminal.Output);
        string     header = string.Concat(Enumerable.Range(1, 4).Select(x => screen[x, 1].Glyph));

        Assert.Equal("NAME", header);
    }

    [Fact]
    public void ScrollSelectedIntoView_Leaves_An_Empty_List_At_The_Top()
    {
        ListViewControl listView = GetDefaultListView();

        listView.ScrollSelectedIntoView();
        listView.Items.Add(new ListViewItem("Item 0"));
        listView.Draw();

        Assert.Equal(0, listView.TopIndex);
    }

    [Fact]
    public void ScrollSelectedIntoView_Scrolls_Straight_After_The_Items_Are_Rebuilt()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        listView.Items.Clear();

        for (int i = 0; i < 10; i++) {
            listView.Items.Add(new ListViewItem($"Item {i}"));
        }

        listView.SelectedIndex = 9;
        listView.ScrollSelectedIntoView();

        Assert.Equal(2, listView.TopIndex);
    }

    [Fact]
    public void SelectedIndex_Sets_Correctly()
    {
        ListViewControl listView = GetDefaultListView();
        listView.Items.Add(new ListViewItem("Item 0"));
        listView.Items.Add(new ListViewItem("Item 1"));
        listView.SelectedIndex = 1;

        Assert.Equal(1, listView.SelectedIndex);
    }

    [Fact]
    public void SelectedIndex_Throws_ArgumentOutOfRangeException_For_Invalid_Index()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item        = new ("Item 0");
        listView.Items.Add(item);

        Assert.Throws<ArgumentOutOfRangeException>(() => listView.SelectedIndex = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => listView.SelectedIndex = 1);
    }

    [Fact]
     public void SelectedItem_Returns_Correct_Item()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item0       = new("Item 0");
        ListViewItem item1       = new("Item 1");
        listView.Items.Add(item0);
        listView.Items.Add(item1);
        listView.SelectedIndex = 1;

        Assert.Same(item1, listView.SelectedItem);
    }

    [Fact]
    public void Selected_Row_Does_Not_Preserve_A_Sub_Item_That_Only_Changed_Its_Foreground()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        ListViewSubItem cell     = listView.Items[0].SubItems[1];
        cell.BackgroundColor = rowBackground;
        cell.ForegroundColor = cellForeground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        Assert.DoesNotContain(Fg(cellForeground), row);
        Assert.Contains(Bg(ConsolePalette.Gray), row);
    }

    [Fact]
    public void Selected_Row_Keeps_A_Sub_Item_That_Set_Its_Own_Background()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        listView.Items[0].SubItems[1].BackgroundColor = cellBackground;
        listView.Items[0].SubItems[1].ForegroundColor = cellForeground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        // The custom cell survives the selection band...
        Assert.Contains(Bg(cellBackground), row);
        Assert.Contains(Fg(cellForeground), row);
        // ...while the untouched cell and the trailing filler take the unfocused highlight.
        Assert.Contains(Bg(ConsolePalette.Gray), row);
    }

    [Fact]
    public void Selected_Row_Keeps_The_Colours_Of_A_Metre_Column()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        listView.BackgroundColour = ConsolePalette.Transparent;

        listView.ColumnHeaders[1].ColumnStyle = ListViewColumnStyle.Metre;

        ListViewSubItem cell = listView.Items[0].SubItems[1];
        cell.Text            = "50";
        cell.BackgroundColor = ConsolePalette.Transparent;
        cell.ForegroundColor = cellForeground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        Assert.Contains(Fg(cellForeground), row);
        Assert.Contains(Bg(ConsolePalette.Gray), row);
    }

    [Fact]
    public void Selected_Row_Uses_The_Focused_Highlight_For_Its_Default_Cells()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        listView.BackgroundHighlightColour            = ConsolePalette.Blue;
        listView.ForegroundHighlightColour            = ConsolePalette.Green;
        listView.Focused                              = true;
        listView.Items[0].SubItems[1].BackgroundColor = cellBackground;
        listView.Items[0].SubItems[1].ForegroundColor = cellForeground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        Assert.Contains(Bg(ConsolePalette.Blue), row);   // default cell + filler
        Assert.Contains(Fg(ConsolePalette.Green), row);
        Assert.Contains(Bg(cellBackground), row);        // custom cell preserved
        Assert.Contains(Fg(cellForeground), row);
    }

    [Fact]
    public void Selected_Row_With_No_Custom_Cells_Is_Highlighted_End_To_End()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 0);

        Assert.Contains(Bg(ConsolePalette.Gray), row);
        Assert.Contains(Fg(ConsolePalette.Black), row);
        // No cell paints itself in the list background: the whole strip is the highlight.
        Assert.DoesNotContain(Bg(rowBackground), row);
    }

    [Fact]
    public void Should_Construct_Default()
    {
        Mock<ISystemTerminal> terminal = TerminalMock.Setup();
        ListViewControl listView       = new(terminal.Object);
        
        Assert.Equal(ConsolePalette.Black, listView.BackgroundColour);
        Assert.Equal(ConsolePalette.White, listView.BackgroundHighlightColour);
        Assert.Equal(ConsolePalette.Gray, listView.BackgroundHighlightInactiveColour);
        Assert.Equal(ConsolePalette.White, listView.BorderColour);
        Assert.Empty(listView.ColumnHeaders);
        Assert.Empty(listView.Controls);
        Assert.Empty(listView.EmptyListViewText);
        Assert.True(listView.EnableRowSelect);
        Assert.True(listView.EnableScroll);
        Assert.Empty(listView.FooterText);
        Assert.Equal(ConsolePalette.White, listView.ForegroundColour);
        Assert.Equal(ConsolePalette.Cyan, listView.ForegroundHighlightColour);
        Assert.Equal(ConsolePalette.Black, listView.ForegroundHighlightInactiveColour);
        Assert.Equal(ConsolePalette.Black, listView.HeaderBackgroundColour);
        Assert.Equal(ConsolePalette.White, listView.HeaderForegroundColour);
        Assert.Equal(0, listView.Height);
        Assert.Empty(listView.HeaderText);
        Assert.Empty(listView.Items);
        Assert.NotNull(listView.Name);
        Assert.Null(listView.SelectedItem);
        Assert.Equal(-1, listView.SelectedIndex);
        Assert.True(listView.ShowBorder);
        Assert.False(listView.ShowCheckboxes);
        Assert.True(listView.ShowColumnHeaders);
        Assert.True(0 == listView.TabIndex);
        Assert.False(listView.TabStop);
        Assert.True(listView.Visible);
        Assert.Equal(0, listView.Width);
        Assert.Equal(0, listView.X);
        Assert.Equal(0, listView.Y);
    }

    [Fact]
    public void Should_Draw_Header_And_Items()
    {
        ListViewControl listView = CreatePopulatedListView(terminal);
        listView.Draw();

        // Confirm double buffering is used. 
        Assert.Equal(1, terminal.WriteSpanCalls);
        Assert.Equal(0, terminal.WriteCharCalls);
        Assert.Equal(0, terminal.WriteStringCalls);
        Assert.Equal(0, terminal.SetCursorPositionCalls);
        Assert.Equal(0, terminal.ForegroundColorSets);
        Assert.Equal(0, terminal.BackgroundColorSets);

        string output = terminal.Output;
        Assert.Contains("Header 0", output);
        Assert.Contains("Header 1", output);
        Assert.Contains("Item 0", output);
        Assert.Contains("0 SubItem1", output);
        Assert.Contains("Item 1", output);
        Assert.Contains("1 SubItem1", output);
    }

    [Theory]
    [MemberData(nameof(ArrowKeyNoScrollData))]
    public void Should_Not_Scroll_When_EnableScroll_Is_False(ConsoleKeyInfo keyInfo, int selectIndex)
    {
        ListViewControl listView = GetDefaultListView();
        listView.EnableScroll = false;
        listView.Items.Add(new ListViewItem("Item 0"));
        listView.Items.Add(new ListViewItem("Item 1"));
        
        // Move the selection focus to the nominated item by selectIndex.
        listView.SelectedIndex = selectIndex;
        Assert.Equal(selectIndex, listView.SelectedIndex);

        // Send a key press and confirm selection focus has NOT moved.
        bool handled = false;
        listView.KeyPressed(keyInfo, ref handled);
        
        Assert.Equal(selectIndex, listView.SelectedIndex);
    }

    [Fact]
    public void Should_Raise_ItemClicked_EventHandler()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item0       = new("Item 0");
        ListViewItem item1       = new("Item 1");
        
        listView.Items.Add(item0);
        listView.Items.Add(item1);
        listView.SelectedIndex = 0;

        Mock<EventHandler<ListViewItemEventArgs>> mockHandler = new();
        listView.ItemClicked += mockHandler.Object;        

        // Arrow key should raise ItemClicked event.
        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        
        mockHandler.Verify(
            handler => handler(
                It.IsAny<object>(),
                It.Is<ListViewItemEventArgs>(args => args.Item == item1)));
    }

    [Fact]
    public void Should_Raise_ItemSelected_EventHandler()
    {
        ListViewControl listView = GetDefaultListView();
        ListViewItem item0       = new("Item 0");
        ListViewItem item1       = new("Item 1");
        
        listView.Items.Add(item0);
        listView.Items.Add(item1);
        listView.SelectedIndex = 1;

        Mock<EventHandler<ListViewItemEventArgs>> mockHandler = new();
        listView.ItemSelected += mockHandler.Object;        

        // Enter key should raise ItemSelected event.
        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.Enter), ref handled);
        
        mockHandler.Verify(
            handler => handler(
                It.IsAny<object>(),
                It.Is<ListViewItemEventArgs>(args => args.Item == item1)));
    }

    [Theory]
    [MemberData(nameof(ArrowKeyScrollData))]
    public void Should_Scroll_On_Arrow_Keys(ConsoleKeyInfo keyInfo, int selectIndex, int selectedIndex)
    {
        ListViewControl listView = GetDefaultListView();

        string[] items = new string[] { "Item 0", "Item 1", "Item 2", "Item 3", "Item 4" };
        foreach (var item in items) {
            listView.Items.Add(new ListViewItem(item));
        }
        
        // Move the selection focus to the nominated item by selectIndex.
        listView.SelectedIndex = selectIndex;
        Assert.Equal(selectIndex, listView.SelectedIndex);

        // Send a key press and confirm selection focus has moved to the nominated item by selectedIndex.
        bool handled = false;
        listView.KeyPressed(keyInfo, ref handled);
        
        Assert.Equal(selectedIndex, listView.SelectedIndex);
    }

    [Fact]
    public void Should_Set_Initial_Properties()
    {
        Mock<ISystemTerminal> terminal = TerminalMock.Setup();
        ListViewControl listView       = new(terminal.Object) {
            BackgroundColour                  = ConsolePalette.Gray,
            BackgroundHighlightColour         = ConsolePalette.DarkGray,
            BackgroundHighlightInactiveColour = ConsolePalette.DarkGray,
            BorderColour                      = ConsolePalette.Red,
            EmptyListViewText                 = "No Items",
            EnableRowSelect                   = false,
            EnableScroll                      = false,
            FooterText                        = "Footer",
            ForegroundColour                  = ConsolePalette.Blue,
            ForegroundHighlightColour         = ConsolePalette.DarkGray,
            ForegroundHighlightInactiveColour = ConsolePalette.DarkGray,
            HeaderBackgroundColour            = ConsolePalette.Green,
            HeaderForegroundColour            = ConsolePalette.Black,
            HeaderText                        = "Header",
            Height                            = 24,
            ShowBorder                        = false,
            Visible                           =  true,
            Width                             = 80,
            X                                 = 2,
            Y                                 = 2
        };

        Assert.Equal(ConsolePalette.Gray, listView.BackgroundColour);
        Assert.Equal(ConsolePalette.DarkGray, listView.BackgroundHighlightColour);
        Assert.Equal(ConsolePalette.DarkGray, listView.BackgroundHighlightInactiveColour);
        Assert.Equal(ConsolePalette.Red, listView.BorderColour);
        Assert.Equal("No Items", listView.EmptyListViewText);
        Assert.False(listView.EnableRowSelect);
        Assert.False(listView.EnableScroll);
        Assert.Equal("Footer", listView.FooterText);
        Assert.Equal(ConsolePalette.Blue, listView.ForegroundColour);
        Assert.Equal(ConsolePalette.DarkGray, listView.ForegroundHighlightColour);
        Assert.Equal(ConsolePalette.DarkGray, listView.ForegroundHighlightInactiveColour);
        Assert.Equal(ConsolePalette.Green, listView.HeaderBackgroundColour);
        Assert.Equal(ConsolePalette.Black, listView.HeaderForegroundColour);
        Assert.Equal("Header", listView.HeaderText);
        Assert.Equal(24, listView.Height);
        Assert.False(listView.ShowBorder);
        Assert.True(listView.Visible);
        Assert.Equal(80, listView.Width);
        Assert.Equal(2, listView.X);
        Assert.Equal(2, listView.Y);
    }

    [Fact]
    public void Shows_Both_Indicators_On_A_Middle_Page()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw(); // establishes viewPort.RowCount before any key-driven paging

        bool handled = false;
        for (int i = 0; i < 8; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        terminal.Reset();
        listView.Draw();
        string output = terminal.Output;

        Assert.Contains(Up, output);
        Assert.Contains(Down, output);
    }

    [Fact]
    public void Shows_Neither_Indicator_When_Every_Item_Fits()
    {
        ListViewControl listView = BuildOverflowingListView(terminal, itemCount: 3);
        listView.Draw();

        string output = terminal.Output;

        Assert.DoesNotContain(Up, output);
        Assert.DoesNotContain(Down, output);
    }

    [Fact]
    public void Shows_Neither_Indicator_When_Scrolling_Is_Disabled()
    {
        ListViewControl listView = BuildOverflowingListView(terminal, enableScroll: false);
        listView.Draw();

        string output = terminal.Output;

        Assert.DoesNotContain(Up, output);
        Assert.DoesNotContain(Down, output);
    }

    [Fact]
    public void Shows_Neither_Indicator_Without_A_Border()
    {
        ListViewControl listView = BuildOverflowingListView(terminal, showBorder: false);
        listView.Draw();

        string output = terminal.Output;

        Assert.DoesNotContain(Up, output);
        Assert.DoesNotContain(Down, output);
    }

    [Fact]
    public void Shows_Only_The_Down_Indicator_When_Scrolled_To_The_Top()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        string output = terminal.Output;

        Assert.Contains(Down, output);
        Assert.DoesNotContain(Up, output);
    }

    [Fact]
    public void Shows_Only_The_Up_Indicator_When_Scrolled_To_The_Bottom()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw(); // establishes viewPort.RowCount before any key-driven paging

        bool handled = false;
        for (int i = 0; i < 9; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        terminal.Reset();
        listView.Draw();
        string output = terminal.Output;

        Assert.Contains(Up, output);
        Assert.DoesNotContain(Down, output);
    }

    [Fact]
    public void Space_Toggles_The_First_Row_Of_A_List_Filled_From_Empty()
    {
        ListViewControl listView = GetDefaultListView();
        listView.ShowCheckboxes  = true;
        listView.Items.AddRange(new ListViewItem("Item 0"), new ListViewItem("Item 1"));
        listView.Draw();

        bool handled = false;
        listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.Spacebar), ref handled);

        Assert.True(handled);
        Assert.True(listView.Items[0].Checked);
    }

    [Fact]
    public void TopIndex_Follows_Scrolling_And_Resets_When_The_Items_Are_Cleared()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();

        bool handled = false;
        for (int i = 0; i < 9; i++) {
            listView.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        }

        Assert.Equal(2, listView.TopIndex);

        listView.Items.Clear();

        Assert.Equal(0, listView.TopIndex);
    }

    [Fact]
    public void TopIndex_Restored_After_A_Rebuild_Draws_From_That_Item_Within_The_Items()
    {
        ListViewControl listView = BuildOverflowingListView(terminal);
        listView.Draw();
        listView.Items.Clear();

        for (int i = 0; i < 10; i++) {
            listView.Items.Add(new ListViewItem($"Item {i}"));
        }

        listView.TopIndex = 50;

        terminal.Reset();
        listView.Draw();

        // Eight rows fit, so the last page starts at the third item.
        Assert.Equal(2, listView.TopIndex);
        Assert.Contains("Item 2", terminal.Output);
        Assert.DoesNotContain("Item 1 ", terminal.Output);
    }

    [Theory]
    [InlineData("abc", 10, 3, 3)]
    [InlineData("abc", 2, 2, 2)]
    [InlineData("\u001b[31mab\u001b[0mcd", 3, 12, 3)]
    [InlineData("\u001b[31mab\u001b[0mcd", 10, 13, 4)]
    [InlineData("\u001b[31mabc", 0, 5, 0)]
    public void TruncateToVisibleWidth_Counts_Only_The_Visible_Columns(
        string text,
        int    maxWidth,
        int    expectedLength,
        int    expectedWidth)
    {
        int length = ListViewControl.TruncateToVisibleWidth(text, maxWidth, out int width);

        Assert.Equal(expectedLength, length);
        Assert.Equal(expectedWidth, width);
    }

    [Theory]
    [InlineData("")]
    [InlineData("N/A")]
    [InlineData("NaN")]
    [InlineData("40%")]
    [InlineData("23,5")]
    public void TryGetMetreCells_Is_False_For_Anything_But_A_Number(string text) =>
        Assert.False(ListViewControl.TryGetMetreCells(text, 10, out _));

    [Theory]
    [InlineData("0",    0)]
    [InlineData("0.1",  1)]
    [InlineData("4",    1)]
    [InlineData("25",   3)]
    [InlineData("30",   3)]
    [InlineData("50",   5)]
    [InlineData("70",   7)]
    [InlineData("100",  10)]
    [InlineData("120",  10)]
    [InlineData("-50",  0)]
    public void TryGetMetreCells_Rounds_To_Whole_Cells_And_Shows_Any_Load(string text, int expected)
    {
        Assert.True(ListViewControl.TryGetMetreCells(text, 10, out int cells));
        Assert.Equal(expected, cells);
    }

    [Fact]
    public void Unselected_Row_Is_Never_Highlighted_Even_With_A_Custom_Cell()
    {
        ListViewControl listView = BuildColourfulListView(terminal);
        listView.Items[1].SubItems[1].BackgroundColor = cellBackground;
        listView.Draw();

        string row = RowSegment(terminal.Output, screenRow: 1);

        Assert.Contains(Bg(cellBackground), row);
        Assert.DoesNotContain(Bg(ConsolePalette.Gray), row);
    }

    private string VisibleBottomBorder()
    {
        // The bottom border row as the terminal shows it, colour sequences removed.
        string row = Assert.Single(moveToEscape.Split(terminal.Output), segment => segment.Contains('╰'));
        return ansiEscape.Replace(row, string.Empty);
    }

    private static IEnumerable<int> WrittenRows(string output) =>
        moveToEscape
            .Matches(output)
            .Select(move => int.Parse(move.Value[2..move.Value.IndexOf(';')]) - 1);
}
