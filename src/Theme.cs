using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace Gk64Rgb
{
    /// Windows 11 colors for the current light or dark theme and accent, read when the app starts.
    public static class Theme
    {
        static readonly string[] Names = { "Base", "Card", "CardStroke", "Fill", "Hover", "Pressed", "Stroke", "Strong", "Text", "Muted", "Flyout", "Thumb", "OnAccent" };
        static readonly string[] DarkColours = { "#202020", "#0DFFFFFF", "#19000000", "#0FFFFFFF", "#15FFFFFF", "#08FFFFFF", "#18FFFFFF", "#8BFFFFFF", "#FFFFFF", "#C5FFFFFF", "#2C2C2C", "#454545", "#000000" };
        static readonly string[] LightColours = { "#F3F3F3", "#B3FFFFFF", "#0F000000", "#B3FFFFFF", "#80F9F9F9", "#4DF9F9F9", "#1F000000", "#72000000", "#E4000000", "#9E000000", "#F9F9F9", "#FFFFFF", "#FFFFFF" };

        public static bool Dark
        {
            get { object v = Read(@"Themes\Personalize", "AppsUseLightTheme"); return !(v is int) || (int)v == 0; }
        }

        static object Read(string key, string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\" + key)) return k == null ? null : k.GetValue(name);
        }

        /// The accent palette runs from lightest to darkest, four bytes a shade; Windows uses a light one on dark and a dark one on light.
        static string Accent(bool dark)
        {
            byte[] p = Read(@"Explorer\Accent", "AccentPalette") as byte[];
            int at = dark ? 4 : 16;
            return p == null || p.Length < 19 ? (dark ? "#4CC2FF" : "#0067C0") : Colour.ToHex(new Rgb(p[at], p[at + 1], p[at + 2]));
        }

        public static string Apply(string xaml, bool dark)
        {
            string[] colours = dark ? DarkColours : LightColours;
            for (int i = 0; i < Names.Length; i++) xaml = xaml.Replace("@" + Names[i] + "@", colours[i]);
            return xaml.Replace("@Accent@", Accent(dark));
        }
    }
}
