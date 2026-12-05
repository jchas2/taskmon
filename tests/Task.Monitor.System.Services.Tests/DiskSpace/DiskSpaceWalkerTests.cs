using Task.Monitor.System.Services.DiskSpace;

namespace Task.Monitor.System.Services.Tests.DiskSpace;

public sealed class DiskSpaceWalkerTests : IDisposable
{
    private readonly string root;

    public DiskSpaceWalkerTests()
    {
        root = Path.Combine(Path.GetTempPath(), "DiskSpaceWalkerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
    }

    private string CreateFile(string relativePath, int sizeBytes)
    {
        string fullPath = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllBytes(fullPath, new byte[sizeBytes]);
        return fullPath;
    }

    public void Dispose()
    {
        try {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public void Walk_Attributes_Everything_To_The_Root_Level_Folder_It_Lives_Under()
    {
        CreateFile(Path.Combine("Documents", "resume.docx"), 40);
        CreateFile(Path.Combine("Documents", "Work", "report.xlsx"), 60);
        CreateFile(Path.Combine("Music", "song.mp3"), 500);

        DiskSpaceAccumulator accumulator = new(root);
        DiskSpaceWalker.Walk(root, accumulator, CancellationToken.None);
        DiskSpaceSpecs specs      = accumulator.Snapshot(DiskSpaceScanState.Completed, elapsedMilliseconds: 0);
        DiskSpaceFolderNode music = specs.RootNode!.Children.Single(c => c.Name == "Music");

        Assert.Equal(500, music.TotalBytes);

        DiskSpaceFolderNode documents = specs.RootNode.Children.Single(c => c.Name == "Documents");
       
        Assert.Equal(100, documents.TotalBytes);
        Assert.Empty(documents.Children);
    }

    [Fact]
    public void Walk_Invokes_OnFolderVisited_Once_Per_Directory()
    {
        CreateFile("a.bin", 1);
        CreateFile(Path.Combine("sub1", "b.bin"), 1);
        CreateFile(Path.Combine("sub2", "c.bin"), 1);

        DiskSpaceAccumulator accumulator = new(root);
        int visits                       = 0;

        DiskSpaceWalker.Walk(
            root, 
            accumulator, 
            CancellationToken.None, 
            onFolderVisited: () => visits++);

        Assert.Equal(3, visits);
    }

    [Fact]
    public void Walk_Reports_RootLevelFoldersTotal_And_Completes_All_Of_Them_On_A_Full_Walk()
    {
        CreateFile(Path.Combine("Documents", "resume.docx"), 40);
        CreateFile(Path.Combine("Documents", "Work", "report.xlsx"), 60);
        CreateFile(Path.Combine("Music", "song.mp3"), 500);

        DiskSpaceAccumulator accumulator = new(root);
        DiskSpaceWalker.Walk(root, accumulator, CancellationToken.None);
        DiskSpaceSpecs beforeMarkedComplete = accumulator.Snapshot(DiskSpaceScanState.Scanning, elapsedMilliseconds: 0);
        
        Assert.Equal(2, beforeMarkedComplete.RootLevelFoldersTotal);
        Assert.Equal(1, beforeMarkedComplete.RootLevelFoldersCompleted);

        accumulator.MarkScanComplete();
        DiskSpaceSpecs completed = accumulator.Snapshot(DiskSpaceScanState.Completed, elapsedMilliseconds: 0);
        
        Assert.Equal(2, completed.RootLevelFoldersTotal);
        Assert.Equal(2, completed.RootLevelFoldersCompleted);
    }

    [Fact]
    public void Walk_Reports_The_Largest_Files_In_TopFiles()
    {
        string big = CreateFile("big.bin", 1000);
        CreateFile("small.bin", 10);

        DiskSpaceAccumulator accumulator = new(root);
        DiskSpaceWalker.Walk(root, accumulator, CancellationToken.None);
        DiskSpaceSpecs specs = accumulator.Snapshot(DiskSpaceScanState.Completed, elapsedMilliseconds: 0);

        Assert.Equal(big, specs.TopFiles.First().FullPath);
    }

    [Fact]
    public void Walk_Skips_A_Reparse_Point_Instead_Of_Following_It()
    {
        string realTarget = Path.Combine(root, "RealTarget");
        Directory.CreateDirectory(realTarget);
        File.WriteAllBytes(Path.Combine(realTarget, "inside.bin"), new byte[123]);

        string linkPath = Path.Combine(root, "LinkToSelf");

        try {
            Directory.CreateSymbolicLink(linkPath, root);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) {
            // Bail on the test if link can't be created.
            return;
        }

        DiskSpaceAccumulator accumulator = new(root);

        // A link back to the scan root would eventually stack/queue-overflow, completing is the assertion.
        DiskSpaceWalker.Walk(root, accumulator, CancellationToken.None);

        var specs = accumulator.Snapshot(DiskSpaceScanState.Completed, elapsedMilliseconds: 0);
        Assert.Equal(123, specs.TotalBytesScanned);
    }

    [Fact]
    public void Walk_Sums_File_Sizes_Into_The_Accumulator()
    {
        CreateFile("a.bin", 100);
        CreateFile(Path.Combine("sub", "b.bin"), 250);

        DiskSpaceAccumulator accumulator = new(root);
        DiskSpaceWalker.Walk(root, accumulator, CancellationToken.None);

        var specs = accumulator.Snapshot(DiskSpaceScanState.Completed, elapsedMilliseconds: 0);

        Assert.Equal(350, specs.TotalBytesScanned);
        Assert.Equal(2, specs.FilesScanned);
        Assert.Equal(350, specs.RootNode!.TotalBytes);
    }

    [Fact]
    public void Walk_Throws_OperationCanceled_When_The_Token_Is_Already_Cancelled()
    {
        CreateFile("a.bin", 1);

        DiskSpaceAccumulator accumulator = new(root);
        using CancellationTokenSource cts = new();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => DiskSpaceWalker.Walk(root, accumulator, cts.Token));
    }
}
