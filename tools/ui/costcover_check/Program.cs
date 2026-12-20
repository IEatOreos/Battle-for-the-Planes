// Reads a 488 x 680 RGB picture (raw bytes, rows from the top), finds and paints its mana cost with the game's
// CostCover, prints "x0 x1 y0 y1" (or "none") and writes the cover's pixels.
using System; using System.IO;
class Program
{
    static void Main(string[] a)
    {
        var r = Planes.CostCover.Make(File.ReadAllBytes(a[0]), int.Parse(a[1]), int.Parse(a[2]));
        if (r == null) { Console.WriteLine("none"); return; }
        Console.WriteLine(r.X0 + " " + r.X1 + " " + r.Y0 + " " + r.Y1);
        File.WriteAllBytes(a[3], r.Rgb);
    }
}
