using Boardy.Models;

namespace Boardy.Services;

public enum GeneratedTemplateKind
{
    Flowchart,
    MindMap,
    Table,
    Grid,
    CoordinateGraph,
    RegularPolygon,
    RepeatingPattern,
    ProcessDiagram
}

public static class ShapeGeneratorService
{
    public static List<BoardElement> Generate(
        GeneratedTemplateKind kind,
        double originX,
        double originY,
        string layerId,
        string strokeHex,
        string fillHex,
        int rows = 4,
        int cols = 4,
        int sides = 6)
    {
        var list = new List<BoardElement>();
        string groupId = Guid.NewGuid().ToString("N");

        switch (kind)
        {
            case GeneratedTemplateKind.Flowchart:
                AddFlowchart(list, originX, originY, layerId, groupId, strokeHex, fillHex);
                break;
            case GeneratedTemplateKind.MindMap:
                AddMindMap(list, originX, originY, layerId, groupId, strokeHex, fillHex);
                break;
            case GeneratedTemplateKind.Table:
                AddTable(list, originX, originY, layerId, groupId, strokeHex, fillHex, Math.Clamp(rows, 2, 12), Math.Clamp(cols, 2, 10));
                break;
            case GeneratedTemplateKind.Grid:
                AddGrid(list, originX, originY, layerId, groupId, strokeHex, Math.Clamp(rows, 2, 20), Math.Clamp(cols, 2, 20));
                break;
            case GeneratedTemplateKind.CoordinateGraph:
                AddGraph(list, originX, originY, layerId, groupId, strokeHex);
                break;
            case GeneratedTemplateKind.RegularPolygon:
                list.Add(new ShapeElement
                {
                    LayerId = layerId, GroupId = groupId, Name = $"{sides}-gon",
                    ShapeKind = ShapeKind.Polygon, PolygonSides = Math.Clamp(sides, 3, 16),
                    X = originX, Y = originY, Width = 220, Height = 220,
                    StrokeColorHex = strokeHex, FillColorHex = fillHex, StrokeThickness = 3
                });
                break;
            case GeneratedTemplateKind.RepeatingPattern:
                AddPattern(list, originX, originY, layerId, groupId, strokeHex, fillHex, Math.Clamp(rows, 2, 8), Math.Clamp(cols, 2, 8), Math.Clamp(sides, 3, 8));
                break;
            case GeneratedTemplateKind.ProcessDiagram:
                AddProcessDiagram(list, originX, originY, layerId, groupId, strokeHex, fillHex);
                break;
        }
        return list;
    }

    private static void AddFlowchart(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, string fill)
    {
        var nodes = new (ShapeKind Kind, double X, double Y, double W, double H, string Label, string Tint)[]
        {
            (ShapeKind.RoundedRectangle, ox + 120, oy, 160, 60, "Start", "#FFDCFCE7"),
            (ShapeKind.Rectangle, ox + 110, oy + 100, 180, 64, "Process Step", "#FFDBEAFE"),
            (ShapeKind.Diamond, ox + 115, oy + 206, 170, 96, "Decision?", "#FFFEF3C7"),
            (ShapeKind.RoundedRectangle, ox - 30, oy + 340, 145, 58, "Option A", "#FFFEE2E2"),
            (ShapeKind.RoundedRectangle, ox + 285, oy + 340, 145, 58, "Option B", "#FFE0E7FF")
        };

        foreach (var n in nodes)
        {
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = n.Label,
                ShapeKind = n.Kind, X = n.X, Y = n.Y, Width = n.W, Height = n.H,
                StrokeColorHex = stroke, FillColorHex = n.Tint, StrokeThickness = 2.5,
                CornerRadius = 14, LabelText = n.Label, HasShadow = true
            });
        }

        // Connecting arrows
        list.Add(Arrow(ox + 200, oy + 60, ox + 200, oy + 100, layerId, groupId, stroke));
        list.Add(Arrow(ox + 200, oy + 164, ox + 200, oy + 206, layerId, groupId, stroke));
        list.Add(Arrow(ox + 115, oy + 254, ox + 42, oy + 340, layerId, groupId, stroke));
        list.Add(Arrow(ox + 285, oy + 254, ox + 357, oy + 340, layerId, groupId, stroke));
    }

    private static void AddMindMap(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, string fill)
    {
        double cx = ox + 260, cy = oy + 160;
        var branches = new (double Dx, double Dy, string Title, string Color)[]
        {
            (-240, -110, "Idea 1", "#FFDBEAFE"),
            (180, -110, "Idea 2", "#FFDCFCE7"),
            (-240, 110, "Idea 3", "#FFFEF3C7"),
            (180, 110, "Idea 4", "#FFFCE7F3")
        };

        foreach (var b in branches)
            list.Add(Arrow(cx + 80, cy + 36, cx + b.Dx + 65, cy + b.Dy + 26, layerId, groupId, stroke));

        list.Add(new ShapeElement
        {
            LayerId = layerId, GroupId = groupId, Name = "Central Topic",
            ShapeKind = ShapeKind.Ellipse, X = cx, Y = cy, Width = 160, Height = 72,
            StrokeColorHex = stroke, FillColorHex = "#FFBFDBFE", StrokeThickness = 3,
            LabelText = "Main Topic", HasShadow = true
        });

        foreach (var b in branches)
        {
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = b.Title,
                ShapeKind = ShapeKind.RoundedRectangle, X = cx + b.Dx, Y = cy + b.Dy, Width = 130, Height = 52,
                StrokeColorHex = stroke, FillColorHex = b.Color, StrokeThickness = 2.2,
                CornerRadius = 12, LabelText = b.Title, HasShadow = true
            });
        }
    }

    private static void AddTable(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, string fill, int rows, int cols)
    {
        double cellW = 110, cellH = 44;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                list.Add(new ShapeElement
                {
                    LayerId = layerId, GroupId = groupId, Name = $"Cell {r + 1},{c + 1}",
                    ShapeKind = ShapeKind.Rectangle,
                    X = ox + c * cellW, Y = oy + r * cellH, Width = cellW, Height = cellH,
                    StrokeColorHex = stroke,
                    FillColorHex = r == 0 ? "#FFE2E8F0" : fill,
                    StrokeThickness = 1.6,
                    LabelText = r == 0 ? $"Col {c + 1}" : ""
                });
            }
        }
    }

    private static void AddGrid(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, int rows, int cols)
    {
        double step = 52;
        double totalW = cols * step, totalH = rows * step;
        for (int r = 0; r <= rows; r++)
        {
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = "Grid Line H",
                ShapeKind = ShapeKind.Line,
                X = ox, Y = oy + r * step, EndX = ox + totalW, EndY = oy + r * step,
                StrokeColorHex = stroke, StrokeThickness = (r == 0 || r == rows) ? 2.4 : 1.2
            });
        }
        for (int c = 0; c <= cols; c++)
        {
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = "Grid Line V",
                ShapeKind = ShapeKind.Line,
                X = ox + c * step, Y = oy, EndX = ox + c * step, EndY = oy + totalH,
                StrokeColorHex = stroke, StrokeThickness = (c == 0 || c == cols) ? 2.4 : 1.2
            });
        }
    }

    private static void AddGraph(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke)
    {
        double w = 360, h = 260;
        for (int i = 1; i <= 5; i++)
        {
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = "Grid H",
                ShapeKind = ShapeKind.Line,
                X = ox, Y = oy + h - i * (h / 5), EndX = ox + w, EndY = oy + h - i * (h / 5),
                StrokeColorHex = "#4464748B", StrokeThickness = 1, DashStyle = StrokeDashStyle.Dashed
            });
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = "Grid V",
                ShapeKind = ShapeKind.Line,
                X = ox + i * (w / 5), Y = oy, EndX = ox + i * (w / 5), EndY = oy + h,
                StrokeColorHex = "#4464748B", StrokeThickness = 1, DashStyle = StrokeDashStyle.Dashed
            });
        }
        list.Add(Arrow(ox, oy + h, ox, oy - 14, layerId, groupId, stroke));
        list.Add(Arrow(ox, oy + h, ox + w + 18, oy + h, layerId, groupId, stroke));
        list.Add(new TextElement { LayerId = layerId, GroupId = groupId, Text = "Y", X = ox - 24, Y = oy - 22, Width = 30, Height = 26, FontSize = 16, IsBold = true, ColorHex = stroke });
        list.Add(new TextElement { LayerId = layerId, GroupId = groupId, Text = "X", X = ox + w + 22, Y = oy + h - 14, Width = 30, Height = 26, FontSize = 16, IsBold = true, ColorHex = stroke });
    }

    private static void AddPattern(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, string fill, int rows, int cols, int sides)
    {
        double sz = 56, gap = 14;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                double xOffset = (r % 2 == 1) ? (sz + gap) * 0.5 : 0;
                list.Add(new ShapeElement
                {
                    LayerId = layerId, GroupId = groupId, Name = "Tile",
                    ShapeKind = ShapeKind.Polygon, PolygonSides = sides,
                    X = ox + c * (sz + gap) + xOffset, Y = oy + r * (sz + gap * 0.7),
                    Width = sz, Height = sz,
                    StrokeColorHex = stroke, FillColorHex = fill, StrokeThickness = 1.8
                });
            }
        }
    }

    private static void AddProcessDiagram(List<BoardElement> list, double ox, double oy, string layerId, string groupId, string stroke, string fill)
    {
        string[] steps = ["Discover", "Design", "Build", "Launch"];
        string[] colors = ["#FFDBEAFE", "#FFE0E7FF", "#FFDCFCE7", "#FFFEF3C7"];
        for (int i = 0; i < steps.Length; i++)
        {
            double x = ox + i * 185;
            list.Add(new ShapeElement
            {
                LayerId = layerId, GroupId = groupId, Name = steps[i],
                ShapeKind = ShapeKind.RoundedRectangle, X = x, Y = oy, Width = 140, Height = 64,
                StrokeColorHex = stroke, FillColorHex = colors[i], StrokeThickness = 2.4,
                CornerRadius = 14, LabelText = steps[i], HasShadow = true
            });
            if (i < steps.Length - 1)
                list.Add(Arrow(x + 140, oy + 32, x + 185, oy + 32, layerId, groupId, stroke));
        }
    }

    private static ShapeElement Arrow(double x1, double y1, double x2, double y2, string layerId, string groupId, string stroke) => new()
    {
        LayerId = layerId, GroupId = groupId, Name = "Connector",
        ShapeKind = ShapeKind.Arrow,
        X = x1, Y = y1, EndX = x2, EndY = y2,
        StrokeColorHex = stroke, StrokeThickness = 2.2
    };
}
