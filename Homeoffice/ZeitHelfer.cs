using System.Globalization;

namespace Homeoffice
{
    public static class ZeitHelfer
    {
        static readonly char[] Trennzeichen = { '-', '\u2013', '\u2014' };

        public static void ZeitspanneLesen(string text, out TimeSpan beginn, out TimeSpan ende)
        {
            string[] teile = text.Split(Trennzeichen);
            if (teile.Length != 2)
            {
                throw new FormatException("Arbeitszeit nicht lesbar: '" + text + "'");
            }

            beginn = UhrzeitLesen(teile[0]);
            ende = UhrzeitLesen(teile[1]);

            // Zeiten vertauscht -> tauschen
            if (ende < beginn)
            {
                TimeSpan merker = beginn;
                beginn = ende;
                ende = merker;
            }
        }

        static readonly string[] Uhrzeitformate = { @"h\:mm", @"h\:mm\:ss", @"h\.mm", "%h" };

        public static TimeSpan UhrzeitLesen(string text)
        {
            TimeSpan zeit;
            if (TimeSpan.TryParseExact(text.Trim(), Uhrzeitformate, CultureInfo.InvariantCulture, out zeit))
            {
                return zeit;
            }
            throw new FormatException("Uhrzeit nicht lesbar: '" + text.Trim() + "'");
        }

        public static string MinutenAlsText(long minuten)
        {
            return (minuten / 60) + ":" + (minuten % 60).ToString("00");
        }
    }
}
