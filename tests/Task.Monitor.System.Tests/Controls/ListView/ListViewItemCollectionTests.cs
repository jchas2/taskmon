using Moq;
using Task.Monitor.System.Controls.ListView;
using ListViewControl = Task.Monitor.System.Controls.ListView.ListView;

namespace Task.Monitor.System.Tests.Controls.ListView;

public class ListViewItemCollectionTests
{
    private readonly Mock<ISystemTerminal> terminalMock = new();
    
    public static List<ListViewItem> GetListViewItemData()
        => new() {
            new ListViewItem("Item 1"),
            new ListViewItem("Item 2"),
            new ListViewItem("Item 3")
        };

    [Fact]
    public void Should_AddRange_Items()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());
        
        Assert.True(listview.Items.Count == 3);
        Assert.True(listview.Items[0].Text == "Item 1");
        Assert.True(listview.Items[1].Text == "Item 2");
        Assert.True(listview.Items[2].Text == "Item 3");
    }

    [Fact]
    public void Should_Add_Items()
    {
        ListViewControl listview = new(terminalMock.Object);

        foreach (ListViewItem item in GetListViewItemData()) {
            listview.Items.Add(item);
        }
        
        Assert.True(listview.Items.Count == 3);
        Assert.True(listview.Items[0].Text == "Item 1");
        Assert.True(listview.Items[1].Text == "Item 2");
        Assert.True(listview.Items[2].Text == "Item 3");
    }

    [Fact]
    public void Should_Clear_Items()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());
        
        Assert.True(listview.Items.Count == 3);
        
        listview.Items.Clear();
        
        Assert.True(listview.Items.Count == 0);
    }
    
    [Fact]
    public void Should_Enumerate_Items()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());

        foreach (var item in listview.Items) {
            Assert.NotNull(item);
        }
    }

    [Fact]
    public void Should_Get_Selected_Item()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());

        Assert.NotNull(listview.SelectedItem);
        Assert.True(listview.SelectedItem.Text == "Item 1");
    }

    [Fact]
    public void Should_Move_Items()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());

        listview.Items.Move(listview.Items[0], 2);

        Assert.Equal(["Item 2", "Item 3", "Item 1"], listview.Items.Select(item => item.Text));
    }

    [Fact]
    public void Should_Throw_Moving_An_Item_Not_In_The_List()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());

        Assert.Throws<ArgumentException>(() => listview.Items.Move(new ListViewItem("Item 4"), 0));
    }

    [Fact]
    public void Should_Throw_Moving_To_An_Index_Out_Of_Range()
    {
        ListViewControl listview = new(terminalMock.Object);
        listview.Items.AddRange(GetListViewItemData().ToArray());

        Assert.Throws<ArgumentOutOfRangeException>(() => listview.Items.Move(listview.Items[0], -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => listview.Items.Move(listview.Items[0], 3));
    }

}