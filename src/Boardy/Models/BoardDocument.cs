namespace Boardy.Models;

public sealed class BoardLayer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Layer 1";
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; }
    public double Opacity { get; set; } = 1.0;
    public int Order { get; set; }
}

public sealed class BoardViewport
{
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public double Zoom { get; set; } = 1.0;
}

public sealed class BoardPage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Board 1";
    public BoardAppearance Appearance { get; set; } = BoardThemePreset.All[0].Appearance.Clone();
    public BoardViewport Viewport { get; set; } = new();
    public List<BoardLayer> Layers { get; set; } =
    [
        new BoardLayer { Id = "default", Name = "Main Layer", Order = 0 }
    ];
    public List<BoardElement> Elements { get; set; } = [];
    public bool UseCanvasBounds { get; set; }
    public double CanvasWidth { get; set; } = 3200;
    public double CanvasHeight { get; set; } = 2000;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

    public string ActiveLayerId => Layers.FirstOrDefault()?.Id ?? "default";
}

public sealed class BoardDocument
{
    public string FormatVersion { get; set; } = "1.0";
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Untitled Board";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
    public string ActivePageId { get; set; } = "";
    public List<BoardPage> Pages { get; set; } = [];

    /// <summary>
    /// Embedded asset mapping: assetId -> relative zip entry name (e.g., "assets/abc.png").
    /// </summary>
    public Dictionary<string, string> AssetEntries { get; set; } = new();

    public static BoardDocument CreateDefault(string title = "Untitled Board", BoardStyleId style = BoardStyleId.GlossyWhiteboard)
    {
        var page = new BoardPage
        {
            Name = "Main Board",
            Appearance = BoardThemePreset.GetById(style).Appearance.Clone()
        };
        return new BoardDocument
        {
            Title = title,
            ActivePageId = page.Id,
            Pages = [page]
        };
    }

    public BoardPage GetActivePage()
    {
        var page = Pages.FirstOrDefault(p => p.Id == ActivePageId);
        if (page == null)
        {
            page = Pages.FirstOrDefault();
            if (page == null)
            {
                page = new BoardPage { Name = "Main Board" };
                Pages.Add(page);
            }
            ActivePageId = page.Id;
        }
        return page;
    }
}
