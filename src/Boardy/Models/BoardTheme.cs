using System.Text.Json.Serialization;

namespace Boardy.Models;

public enum BoardStyleId
{
    GlossyWhiteboard,
    MatteWhiteboard,
    DarkBlackboard,
    GreenChalkboard,
    GlassWhiteboard,
    Corkboard,
    GridWhiteboard,
    DottedWhiteboard,
    EngineeringBlueprint,
    TransparentGlass,
    CustomImage
}

public enum FrameStyle
{
    BrushedAluminum,
    WarmOak,
    DarkWalnut,
    MatteBlackMetal,
    FrostedGlass,
    MinimalSlim,
    None
}

public enum BoardPattern
{
    None,
    SquareGrid,
    DottedGrid,
    BlueprintGrid,
    RuledLines,
    IsometricDots
}

public enum SurfaceTextureKind
{
    GlossyEnamel,
    MatteCeramic,
    SlateBlackboard,
    ChalkboardGreen,
    GlassFrosted,
    Cork,
    BlueprintPaper,
    Transparent
}

public sealed class BoardAppearance
{
    public BoardStyleId StyleId { get; set; } = BoardStyleId.GlossyWhiteboard;
    public string BackgroundColorHex { get; set; } = "#FFF8FAFC";
    public string SecondaryColorHex { get; set; } = "#FFEBF0F5";
    public string GridColorHex { get; set; } = "#2664748B";
    public string FrameColorHex { get; set; } = "#FFB8C2CE";
    public SurfaceTextureKind Texture { get; set; } = SurfaceTextureKind.GlossyEnamel;
    public FrameStyle Frame { get; set; } = FrameStyle.BrushedAluminum;
    public BoardPattern Pattern { get; set; } = BoardPattern.None;
    public double TextureIntensity { get; set; } = 0.45;
    public double GlossIntensity { get; set; } = 0.55;
    public double Brightness { get; set; } = 1.0;
    public double FrameThickness { get; set; } = 14.0;
    public double CornerRadius { get; set; } = 12.0;
    public double GridSpacing { get; set; } = 32.0;
    public bool ShowGrid { get; set; } = false;
    public bool ShowMarkerTray { get; set; } = true;
    public bool ShowCornerDetails { get; set; } = true;
    public bool IsDarkSurface { get; set; } = false;
    public string? CustomBackgroundAssetId { get; set; }
    public string? CustomBackgroundPath { get; set; }

    public BoardAppearance Clone() => (BoardAppearance)MemberwiseClone();
}

public sealed class BoardThemePreset
{
    public required BoardStyleId Id { get; init; }
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required string DefaultInkHex { get; init; }
    public required BoardAppearance Appearance { get; init; }

    public static IReadOnlyList<BoardThemePreset> All { get; } = BuildPresets();

    public static BoardThemePreset GetById(BoardStyleId id) =>
        All.FirstOrDefault(p => p.Id == id) ?? All[0];

    private static List<BoardThemePreset> BuildPresets() =>
    [
        new()
        {
            Id = BoardStyleId.GlossyWhiteboard,
            Name = "Classic Glossy",
            Subtitle = "Porcelain enamel with subtle studio glare",
            DefaultInkHex = "#FF1E293B",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.GlossyWhiteboard,
                BackgroundColorHex = "#FFFAFBFD",
                SecondaryColorHex = "#FFEDF2F7",
                GridColorHex = "#1E64748B",
                FrameColorHex = "#FFC2CBD6",
                Texture = SurfaceTextureKind.GlossyEnamel,
                Frame = FrameStyle.BrushedAluminum,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.35,
                GlossIntensity = 0.65,
                FrameThickness = 14,
                CornerRadius = 12,
                ShowMarkerTray = true,
                ShowCornerDetails = true,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.MatteWhiteboard,
            Name = "Matte Ceramic",
            Subtitle = "Low-glare warm ceramic writing surface",
            DefaultInkHex = "#FF1F2937",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.MatteWhiteboard,
                BackgroundColorHex = "#FFF7F5F0",
                SecondaryColorHex = "#FFECE8DF",
                GridColorHex = "#1D78716C",
                FrameColorHex = "#FFC4A484",
                Texture = SurfaceTextureKind.MatteCeramic,
                Frame = FrameStyle.WarmOak,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.55,
                GlossIntensity = 0.12,
                FrameThickness = 16,
                CornerRadius = 10,
                ShowMarkerTray = true,
                ShowCornerDetails = false,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.DarkBlackboard,
            Name = "Dark Blackboard",
            Subtitle = "Deep slate surface with chalk dust grain",
            DefaultInkHex = "#FFF8FAFC",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.DarkBlackboard,
                BackgroundColorHex = "#FF1F242B",
                SecondaryColorHex = "#FF15191E",
                GridColorHex = "#1FFFFFFF",
                FrameColorHex = "#FF4B3A2C",
                Texture = SurfaceTextureKind.SlateBlackboard,
                Frame = FrameStyle.DarkWalnut,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.72,
                GlossIntensity = 0.08,
                FrameThickness = 18,
                CornerRadius = 8,
                ShowMarkerTray = true,
                ShowCornerDetails = true,
                IsDarkSurface = true
            }
        },
        new()
        {
            Id = BoardStyleId.GreenChalkboard,
            Name = "Green Chalkboard",
            Subtitle = "Classic classroom slate in rich forest green",
            DefaultInkHex = "#FFFFFDF5",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.GreenChalkboard,
                BackgroundColorHex = "#FF234738",
                SecondaryColorHex = "#FF1A352A",
                GridColorHex = "#20E2F2EA",
                FrameColorHex = "#FFB08253",
                Texture = SurfaceTextureKind.ChalkboardGreen,
                Frame = FrameStyle.WarmOak,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.75,
                GlossIntensity = 0.10,
                FrameThickness = 18,
                CornerRadius = 8,
                ShowMarkerTray = true,
                ShowCornerDetails = false,
                IsDarkSurface = true
            }
        },
        new()
        {
            Id = BoardStyleId.GlassWhiteboard,
            Name = "Tempered Glass",
            Subtitle = "Architectural glass board with crisp bevel",
            DefaultInkHex = "#FF0F172A",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.GlassWhiteboard,
                BackgroundColorHex = "#FFEAF4F6",
                SecondaryColorHex = "#FFD8ECEF",
                GridColorHex = "#220E7490",
                FrameColorHex = "#FF8FB8C2",
                Texture = SurfaceTextureKind.GlassFrosted,
                Frame = FrameStyle.FrostedGlass,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.30,
                GlossIntensity = 0.85,
                FrameThickness = 10,
                CornerRadius = 14,
                ShowMarkerTray = true,
                ShowCornerDetails = true,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.Corkboard,
            Name = "Natural Corkboard",
            Subtitle = "Warm textured bulletin board for pins & notes",
            DefaultInkHex = "#FF2B1D12",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.Corkboard,
                BackgroundColorHex = "#FFC59767",
                SecondaryColorHex = "#FFB38354",
                GridColorHex = "#245C3E24",
                FrameColorHex = "#FF6B482C",
                Texture = SurfaceTextureKind.Cork,
                Frame = FrameStyle.DarkWalnut,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.88,
                GlossIntensity = 0.05,
                FrameThickness = 18,
                CornerRadius = 8,
                ShowMarkerTray = false,
                ShowCornerDetails = true,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.GridWhiteboard,
            Name = "Grid Whiteboard",
            Subtitle = "Precision ruled square grid on glossy enamel",
            DefaultInkHex = "#FF1E293B",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.GridWhiteboard,
                BackgroundColorHex = "#FFFDFEFF",
                SecondaryColorHex = "#FFF1F5F9",
                GridColorHex = "#2E64748B",
                FrameColorHex = "#FFB6C0CC",
                Texture = SurfaceTextureKind.GlossyEnamel,
                Frame = FrameStyle.BrushedAluminum,
                Pattern = BoardPattern.SquareGrid,
                GridSpacing = 32,
                ShowGrid = true,
                TextureIntensity = 0.25,
                GlossIntensity = 0.45,
                FrameThickness = 14,
                CornerRadius = 12,
                ShowMarkerTray = true,
                ShowCornerDetails = true,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.DottedWhiteboard,
            Name = "Dotted Studio",
            Subtitle = "Minimalist dot matrix for sketching & layout",
            DefaultInkHex = "#FF1E293B",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.DottedWhiteboard,
                BackgroundColorHex = "#FFFAFBFD",
                SecondaryColorHex = "#FFF0F4F8",
                GridColorHex = "#5064748B",
                FrameColorHex = "#FF334155",
                Texture = SurfaceTextureKind.MatteCeramic,
                Frame = FrameStyle.MatteBlackMetal,
                Pattern = BoardPattern.DottedGrid,
                GridSpacing = 28,
                ShowGrid = true,
                TextureIntensity = 0.28,
                GlossIntensity = 0.22,
                FrameThickness = 12,
                CornerRadius = 12,
                ShowMarkerTray = true,
                ShowCornerDetails = false,
                IsDarkSurface = false
            }
        },
        new()
        {
            Id = BoardStyleId.EngineeringBlueprint,
            Name = "Blueprint",
            Subtitle = "Cyanotype technical drafting board & fine grid",
            DefaultInkHex = "#FFFFFFFF",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.EngineeringBlueprint,
                BackgroundColorHex = "#FF0F4C81",
                SecondaryColorHex = "#FF0A355C",
                GridColorHex = "#48BAE6FF",
                FrameColorHex = "#FF2C3E50",
                Texture = SurfaceTextureKind.BlueprintPaper,
                Frame = FrameStyle.MatteBlackMetal,
                Pattern = BoardPattern.BlueprintGrid,
                GridSpacing = 24,
                ShowGrid = true,
                TextureIntensity = 0.45,
                GlossIntensity = 0.14,
                FrameThickness = 14,
                CornerRadius = 8,
                ShowMarkerTray = false,
                ShowCornerDetails = true,
                IsDarkSurface = true
            }
        },
        new()
        {
            Id = BoardStyleId.TransparentGlass,
            Name = "Transparent Glass",
            Subtitle = "See-through desktop overlay annotation glass",
            DefaultInkHex = "#FFFF4D4F",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.TransparentGlass,
                BackgroundColorHex = "#30E2F1FA",
                SecondaryColorHex = "#18BFD9EA",
                GridColorHex = "#24FFFFFF",
                FrameColorHex = "#88D0E4F2",
                Texture = SurfaceTextureKind.Transparent,
                Frame = FrameStyle.FrostedGlass,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.15,
                GlossIntensity = 0.70,
                FrameThickness = 8,
                CornerRadius = 16,
                ShowMarkerTray = false,
                ShowCornerDetails = true,
                IsDarkSurface = true
            }
        },
        new()
        {
            Id = BoardStyleId.CustomImage,
            Name = "Custom Image",
            Subtitle = "Load your own background photograph or texture",
            DefaultInkHex = "#FF1E293B",
            Appearance = new BoardAppearance
            {
                StyleId = BoardStyleId.CustomImage,
                BackgroundColorHex = "#FFF8FAFC",
                SecondaryColorHex = "#FFE2E8F0",
                GridColorHex = "#2464748B",
                FrameColorHex = "#FF94A3B8",
                Texture = SurfaceTextureKind.GlossyEnamel,
                Frame = FrameStyle.MinimalSlim,
                Pattern = BoardPattern.None,
                TextureIntensity = 0.20,
                GlossIntensity = 0.25,
                FrameThickness = 10,
                CornerRadius = 12,
                ShowMarkerTray = false,
                ShowCornerDetails = false,
                IsDarkSurface = false
            }
        }
    ];
}
