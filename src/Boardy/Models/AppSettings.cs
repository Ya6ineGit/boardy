namespace Boardy.Models;

public sealed class RecentBoardEntry
{
    public string FilePath { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime LastOpenedUtc { get; set; } = DateTime.UtcNow;
    public BoardStyleId StyleId { get; set; } = BoardStyleId.GlossyWhiteboard;
}

public enum ToolbarDockPosition
{
    Left,
    Right,
    Top,
    Bottom
}

public sealed class ShortcutBinding
{
    public string ActionId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Gesture { get; set; } = "";
}

public sealed class AppSettings
{
    public double WindowWidth { get; set; } = 1360;
    public double WindowHeight { get; set; } = 840;
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public bool IsMaximized { get; set; }
    public bool AlwaysOnTop { get; set; }
    public double WindowOpacity { get; set; } = 1.0;
    public bool FramelessMode { get; set; }
    public bool ShowRightPanel { get; set; } = true;
    public bool ShowMinimap { get; set; } = true;
    public bool ShowStatusBar { get; set; } = true;
    public bool CompactToolbar { get; set; }
    public ToolbarDockPosition ToolbarPosition { get; set; } = ToolbarDockPosition.Left;
    public List<string> HiddenTools { get; set; } = [];
    public List<string> PinnedTools { get; set; } = ["Select", "Pen", "ThickMarker", "Highlighter", "Eraser", "Shape", "SmartShape", "Text", "StickyNote"];
    public List<string> ToolOrder { get; set; } = [];
    public bool SnapToGrid { get; set; }
    public bool SmartGuides { get; set; } = true;
    public bool AutoSaveEnabled { get; set; } = true;
    public int AutoSaveIntervalSeconds { get; set; } = 60;
    public BoardStyleId DefaultTheme { get; set; } = BoardStyleId.GlossyWhiteboard;
    public List<string> SavedColors { get; set; } = ["#FF1E293B", "#FF2563EB", "#FFDC2626", "#FF16A34A", "#FFFACC15", "#FF9333EA"];
    public List<string> RecentColors { get; set; } = ["#FF1E293B", "#FF2563EB", "#FFDC2626", "#FF16A34A"];
    public List<RecentBoardEntry> RecentBoards { get; set; } = [];
    public List<ShortcutBinding> Shortcuts { get; set; } = DefaultShortcuts();
    public bool DarkUiChrome { get; set; } = true;

    public static List<ShortcutBinding> DefaultShortcuts() =>
    [
        new() { ActionId = "Undo", DisplayName = "Undo", Gesture = "Ctrl+Z" },
        new() { ActionId = "Redo", DisplayName = "Redo", Gesture = "Ctrl+Y" },
        new() { ActionId = "Copy", DisplayName = "Copy", Gesture = "Ctrl+C" },
        new() { ActionId = "Cut", DisplayName = "Cut", Gesture = "Ctrl+X" },
        new() { ActionId = "Paste", DisplayName = "Paste", Gesture = "Ctrl+V" },
        new() { ActionId = "SelectAll", DisplayName = "Select All", Gesture = "Ctrl+A" },
        new() { ActionId = "Delete", DisplayName = "Delete Selection", Gesture = "Delete" },
        new() { ActionId = "Duplicate", DisplayName = "Duplicate", Gesture = "Ctrl+D" },
        new() { ActionId = "Save", DisplayName = "Save Board", Gesture = "Ctrl+S" },
        new() { ActionId = "SaveAs", DisplayName = "Save As", Gesture = "Ctrl+Shift+S" },
        new() { ActionId = "Open", DisplayName = "Open Board", Gesture = "Ctrl+O" },
        new() { ActionId = "New", DisplayName = "New Board", Gesture = "Ctrl+N" },
        new() { ActionId = "ZoomFit", DisplayName = "Zoom to Fit", Gesture = "Ctrl+0" },
        new() { ActionId = "ZoomReset", DisplayName = "Reset Zoom (100%)", Gesture = "Ctrl+1" },
        new() { ActionId = "ToggleFullscreen", DisplayName = "Fullscreen", Gesture = "F11" },
        new() { ActionId = "Group", DisplayName = "Group", Gesture = "Ctrl+G" },
        new() { ActionId = "Ungroup", DisplayName = "Ungroup", Gesture = "Ctrl+Shift+G" },
        new() { ActionId = "ToolSelect", DisplayName = "Select Tool", Gesture = "V" },
        new() { ActionId = "ToolPen", DisplayName = "Pen Tool", Gesture = "P" },
        new() { ActionId = "ToolEraser", DisplayName = "Eraser Tool", Gesture = "E" },
        new() { ActionId = "ToolText", DisplayName = "Text Tool", Gesture = "T" },
        new() { ActionId = "ToolShape", DisplayName = "Shape Tool", Gesture = "S" },
        new() { ActionId = "Cancel", DisplayName = "Cancel Operation", Gesture = "Escape" }
    ];
}
