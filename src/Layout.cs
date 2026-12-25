using System.Collections.Generic;
using System.Linq;

namespace Gk64Rgb
{
    public sealed class Key
    {
        public string Id, Label;
        public int Led;             // position in the keyboard's 132-light frame
        public int Scan;            // set-1 scan code, 0 when the key never reaches Windows
        public bool Extended;       // scan code carries the E0 prefix
        public double X, Y, Width;  // drawing units, 50 per key cap
        public double CentreX { get { return X + Width / 2; } }
        public double CentreY { get { return Y + Layout.KeyHeight / 2; } }
    }

    /// The GK64 RGB (model 655491084) key map.
    public static class Layout
    {
        public const uint ModelId = 655491084;
        public const double KeyHeight = 50, Width = 806, Height = 274;
        const int E0 = 0x100;

        // id, label, light, scan code, x, width
        static readonly object[][][] Rows =
        {
            new[] { K("Esc","Esc",22,0x01,0,50), K("1","1",23,0x02,54,50), K("2","2",24,0x03,108,50), K("3","3",25,0x04,162,50),
                K("4","4",26,0x05,216,50), K("5","5",27,0x06,270,50), K("6","6",28,0x07,324,50), K("7","7",29,0x08,378,50),
                K("8","8",30,0x09,432,50), K("9","9",31,0x0A,486,50), K("0","0",32,0x0B,540,50), K("Minus","-",33,0x0C,594,50),
                K("Equals","=",34,0x0D,648,50), K("Backspace","Back",36,0x0E,702,104) },
            new[] { K("Tab","Tab",44,0x0F,0,80), K("Q","Q",45,0x10,84,50), K("W","W",46,0x11,138,50), K("E","E",47,0x12,192,50),
                K("R","R",48,0x13,246,50), K("T","T",49,0x14,300,50), K("Y","Y",50,0x15,354,50), K("U","U",51,0x16,408,50),
                K("I","I",52,0x17,462,50), K("O","O",53,0x18,516,50), K("P","P",54,0x19,570,50), K("LBracket","[",55,0x1A,624,50),
                K("RBracket","]",56,0x1B,678,50), K("Backslash","\\",58,0x2B,732,74) },
            new[] { K("Caps","Caps",66,0x3A,0,92), K("A","A",67,0x1E,96,50), K("S","S",68,0x1F,150,50), K("D","D",69,0x20,204,50),
                K("F","F",70,0x21,258,50), K("G","G",71,0x22,312,50), K("H","H",72,0x23,366,50), K("J","J",73,0x24,420,50),
                K("K","K",74,0x25,474,50), K("L","L",75,0x26,528,50), K("Semicolon",";",76,0x27,582,50), K("Quote","'",77,0x28,636,50),
                K("Enter","Enter",79,0x1C,690,116) },
            new[] { K("LShift","Shift",88,0x2A,0,118), K("Z","Z",90,0x2C,122,50), K("X","X",91,0x2D,176,50), K("C","C",92,0x2E,230,50),
                K("V","V",93,0x2F,284,50), K("B","B",94,0x30,338,50), K("N","N",95,0x31,392,50), K("M","M",96,0x32,446,50),
                K("Comma",",",97,0x33,500,46), K("Period",".",98,0x34,550,46), K("Slash","/",99,0x35,600,44), K("RShift","Shift",100,0x36,648,50),
                K("Up","\u2191",101,E0|0x48,702,50), K("Delete","Del",102,E0|0x53,756,50) },
            new[] { K("LCtrl","Ctrl",110,0x1D,0,64), K("LWin","Win",111,E0|0x5B,68,64), K("LAlt","Alt",112,0x38,136,64), K("Space","",116,0x39,204,332),
                K("Fn","Fn",120,0,540,50), K("RCtrl","Ctrl",121,E0|0x1D,594,50), K("Left","\u2190",122,E0|0x4B,648,50),
                K("Down","\u2193",123,E0|0x50,702,50), K("Right","\u2192",124,E0|0x4D,756,50) }
        };

        public static readonly List<Key> Keys = Build();
        static readonly Dictionary<string, Key> ids = Keys.ToDictionary(k => k.Id);
        static readonly Dictionary<int, Key> scans = Keys.Where(k => k.Scan != 0).ToDictionary(k => k.Scan | (k.Extended ? E0 : 0));

        static object[] K(string id, string label, int led, int scan, double x, double width) { return new object[] { id, label, led, scan, x, width }; }

        static List<Key> Build()
        {
            List<Key> keys = new List<Key>();
            for (int row = 0; row < Rows.Length; row++)
                foreach (object[] k in Rows[row])
                    keys.Add(new Key
                    {
                        Id = (string)k[0], Label = (string)k[1], Led = (int)k[2], Scan = (int)k[3] & 0xFF, Extended = ((int)k[3] & E0) != 0,
                        X = (double)k[4], Y = row * 56, Width = (double)k[5]
                    });
            return keys;
        }

        public static Key ById(string id) { Key k; return id != null && ids.TryGetValue(id, out k) ? k : null; }
        public static Key FromScanCode(int scan, bool extended) { Key k; return scans.TryGetValue(scan | (extended ? E0 : 0), out k) ? k : null; }
    }
}
