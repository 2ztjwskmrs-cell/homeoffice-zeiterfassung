using System.Globalization;
using ClosedXML.Excel;

namespace Homeoffice
{
    public static class ExcelImport
    {
        const string ZelleNachname = "B3";
        const string ZelleVorname = "B4";
        const int ErsteDatenzeile = 7;

        const int SpalteDatum = 1;        // A
        const int SpalteTaetigkeit = 2;   // B
        const int SpalteArbeitszeit = 3;  // C
        // Spalte D wird nicht gelesen, die Dauer wird aus Beginn/Ende berechnet
        const int SpalteVorgesetzter = 5; // E

        public static string[] DateienSuchen(string ordner)
        {
            List<string> treffer = new List<string>();
            foreach (string pfad in Directory.GetFiles(ordner, "*.xlsx"))
            {
                string name = Path.GetFileName(pfad).ToLower();
                if (name.StartsWith("homeoffice_") || name.StartsWith("homeoffice-"))
                {
                    treffer.Add(pfad);
                }
            }
            treffer.Sort();
            return treffer.ToArray();
        }

        public static List<Eintrag> DateiLesen(string pfad, out List<string> zeilenFehler)
        {
            List<Eintrag> eintraege = new List<Eintrag>();
            zeilenFehler = new List<string>();

            // geht auch wenn die Datei gerade in Excel offen ist
            using (FileStream stream = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (XLWorkbook mappe = new XLWorkbook(stream))
            {
                IXLWorksheet blatt = mappe.Worksheet(1);

                string nachname = blatt.Cell(ZelleNachname).GetFormattedString().Trim();
                string vorname = blatt.Cell(ZelleVorname).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(nachname) || string.IsNullOrWhiteSpace(vorname))
                {
                    throw new FormatException("Name oder Vorname fehlt (Zellen " + ZelleNachname + "/" + ZelleVorname + ").");
                }

                int letzteZeile = 0;
                IXLRow letzteBenutzte = blatt.LastRowUsed();
                if (letzteBenutzte != null)
                {
                    letzteZeile = letzteBenutzte.RowNumber();
                }
                for (int zeile = ErsteDatenzeile; zeile <= letzteZeile; zeile++)
                {
                    IXLCell zelleDatum = blatt.Cell(zeile, SpalteDatum);
                    string taetigkeit = blatt.Cell(zeile, SpalteTaetigkeit).GetFormattedString().Trim();
                    string arbeitszeit = blatt.Cell(zeile, SpalteArbeitszeit).GetString().Trim();
                    string vorgesetzter = blatt.Cell(zeile, SpalteVorgesetzter).GetFormattedString().Trim();

                    // leere Zeilen überspringen
                    if (string.IsNullOrWhiteSpace(zelleDatum.GetFormattedString()) &&
                        taetigkeit.Length == 0 && arbeitszeit.Length == 0 && vorgesetzter.Length == 0)
                    {
                        continue;
                    }

                    try
                    {
                        if (taetigkeit.Length == 0 || vorgesetzter.Length == 0)
                        {
                            throw new FormatException("Tätigkeit oder Vorgesetzter fehlt.");
                        }

                        Eintrag e = new Eintrag();
                        e.Nachname = nachname;
                        e.Vorname = vorname;
                        e.Datum = DatumLesen(zelleDatum);
                        e.Taetigkeit = taetigkeit;
                        e.Vorgesetzter = vorgesetzter;

                        ZeitHelfer.ZeitspanneLesen(arbeitszeit, out e.Beginn, out e.Ende);

                        eintraege.Add(e);
                    }
                    catch (FormatException ex)
                    {
                        zeilenFehler.Add("Zeile " + zeile + ": " + ex.Message);
                    }
                }
            }

            return eintraege;
        }

        static readonly string[] Datumsformate = { "d.M.yyyy", "d.M.yy" };

        static DateTime DatumLesen(IXLCell zelle)
        {
            if (zelle.DataType == XLDataType.DateTime)
            {
                return zelle.GetDateTime().Date;
            }
            if (zelle.DataType == XLDataType.Number)
            {
                // Excel speichert ein Datum intern als Zahl
                return DateTime.FromOADate(zelle.GetDouble()).Date;
            }

            string text = zelle.GetString().Trim();
            DateTime datum;
            if (DateTime.TryParseExact(text, Datumsformate, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out datum))
            {
                return datum;
            }
            throw new FormatException("Datum nicht lesbar: '" + text + "'");
        }
    }
}
