using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;

// Paths to branding images
string basePath = Path.Combine(
    AppContext.BaseDirectory, "..", "..", "..", "..", "src", "Web", "wwwroot", "branding");

string logoPath = Path.GetFullPath(Path.Combine(basePath, "logo.png"));
string republicPath = Path.GetFullPath(Path.Combine(basePath, "republic_header.png"));
string ministryPath = Path.GetFullPath(Path.Combine(basePath, "ministry_header.png"));

Console.WriteLine($"Logo:     {logoPath} => {File.Exists(logoPath)}");
Console.WriteLine($"Republic: {republicPath} => {File.Exists(republicPath)}");
Console.WriteLine($"Ministry: {ministryPath} => {File.Exists(ministryPath)}");

string outputDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "output");
Directory.CreateDirectory(outputDir);

// ─── Test 1: RTL + FreeFloating (current code) ───
{
    using var wb = new XLWorkbook();
    var ws = wb.Worksheets.Add("RTL-FreeFloat");
    ws.RightToLeft = true;
    ws.ShowGridLines = false;

    for (int c = 1; c <= 5; c++) ws.Column(c).Width = 20;
    for (int r = 1; r <= 3; r++) ws.Row(r).Height = 34;

    ws.Cell(3, 1).Value = "الإدارة العامة";

    AddImage(ws, republicPath, 1, 1, 220, 32, 2, 4, XLPicturePlacement.FreeFloating, "republic");
    AddImage(ws, ministryPath, 2, 1, 220, 32, 2, 4, XLPicturePlacement.FreeFloating, "ministry");
    AddImage(ws, logoPath, 1, 3, 95, 100, 10, 8, XLPicturePlacement.FreeFloating, "logo");

    string path = Path.GetFullPath(Path.Combine(outputDir, "test1_rtl_freefloat.xlsx"));
    wb.SaveAs(path);
    Console.WriteLine($"\nTest 1 saved: {path}");
}

// ─── Test 2: RTL + Move (original code) ───
{
    using var wb = new XLWorkbook();
    var ws = wb.Worksheets.Add("RTL-Move");
    ws.RightToLeft = true;
    ws.ShowGridLines = false;

    for (int c = 1; c <= 5; c++) ws.Column(c).Width = 20;
    for (int r = 1; r <= 3; r++) ws.Row(r).Height = 34;

    ws.Cell(3, 1).Value = "الإدارة العامة";

    AddImage(ws, republicPath, 1, 1, 220, 32, 2, 4, XLPicturePlacement.Move, "republic");
    AddImage(ws, ministryPath, 2, 1, 220, 32, 2, 4, XLPicturePlacement.Move, "ministry");
    AddImage(ws, logoPath, 1, 3, 95, 100, 10, 8, XLPicturePlacement.Move, "logo");

    string path = Path.GetFullPath(Path.Combine(outputDir, "test2_rtl_move.xlsx"));
    wb.SaveAs(path);
    Console.WriteLine($"Test 2 saved: {path}");
}

// ─── Test 3: LTR (no RTL) + Move ───
{
    using var wb = new XLWorkbook();
    var ws = wb.Worksheets.Add("LTR-Move");
    ws.RightToLeft = false;
    ws.ShowGridLines = false;

    for (int c = 1; c <= 5; c++) ws.Column(c).Width = 20;
    for (int r = 1; r <= 3; r++) ws.Row(r).Height = 34;

    ws.Cell(3, 1).Value = "الإدارة العامة";

    AddImage(ws, republicPath, 1, 1, 220, 32, 2, 4, XLPicturePlacement.Move, "republic");
    AddImage(ws, ministryPath, 2, 1, 220, 32, 2, 4, XLPicturePlacement.Move, "ministry");
    AddImage(ws, logoPath, 1, 3, 95, 100, 10, 8, XLPicturePlacement.Move, "logo");

    string path = Path.GetFullPath(Path.Combine(outputDir, "test3_ltr_move.xlsx"));
    wb.SaveAs(path);
    Console.WriteLine($"Test 3 saved: {path}");
}

// ─── Test 4: RTL + MoveAndSize ───
{
    using var wb = new XLWorkbook();
    var ws = wb.Worksheets.Add("RTL-MoveAndSize");
    ws.RightToLeft = true;
    ws.ShowGridLines = false;

    for (int c = 1; c <= 5; c++) ws.Column(c).Width = 20;
    for (int r = 1; r <= 3; r++) ws.Row(r).Height = 34;

    ws.Cell(3, 1).Value = "الإدارة العامة";

    AddImage(ws, republicPath, 1, 1, 220, 32, 2, 4, XLPicturePlacement.MoveAndSize, "republic");
    AddImage(ws, ministryPath, 2, 1, 220, 32, 2, 4, XLPicturePlacement.MoveAndSize, "ministry");
    AddImage(ws, logoPath, 1, 3, 95, 100, 10, 8, XLPicturePlacement.MoveAndSize, "logo");

    string path = Path.GetFullPath(Path.Combine(outputDir, "test4_rtl_moveandsize.xlsx"));
    wb.SaveAs(path);
    Console.WriteLine($"Test 4 saved: {path}");
}

Console.WriteLine("\nDone! Open the files in Excel to compare.");

static void AddImage(IXLWorksheet ws, string filePath, int row, int col,
    int maxW, int maxH, int offX, int offY, XLPicturePlacement placement, string name)
{
    if (!File.Exists(filePath))
    {
        Console.WriteLine($"  SKIP (not found): {filePath}");
        return;
    }

    try
    {
        using var ms = new MemoryStream(File.ReadAllBytes(filePath));
        var pic = ws.AddPicture(ms, name);

        double ow = pic.OriginalWidth;
        double oh = pic.OriginalHeight;
        Console.WriteLine($"  {name}: {ow}x{oh}px");

        if (ow > 0 && oh > 0)
        {
            double scale = Math.Min(1.0, Math.Min((double)maxW / ow, (double)maxH / oh));
            pic.Scale(scale, true);
        }

        pic.MoveTo(ws.Cell(row, col), offX, offY);
        pic.WithPlacement(placement);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  ERROR {name}: {ex.Message}");
    }
}
