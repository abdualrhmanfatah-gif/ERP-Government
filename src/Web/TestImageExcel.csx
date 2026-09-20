// Quick test: verify ClosedXML AddPicture(Stream, string) overload behavior
using System;
using System.IO;
using ClosedXML.Excel;

var logoPath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "branding", "logo.png");
Console.WriteLine($"Logo path: {logoPath}");
Console.WriteLine($"Exists: {File.Exists(logoPath)}");

if (File.Exists(logoPath))
{
    var fi = new FileInfo(logoPath);
    Console.WriteLine($"Size: {fi.Length} bytes");
}
