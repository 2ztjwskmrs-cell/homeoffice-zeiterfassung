using System.Globalization;
using ClosedXML.Excel;

namespace Homeoffice
{
    /// <summary>
    /// Liest die Homeoffice-Excel-Dateien ein (Extract-Schritt des ETL-Prozesses).
    /// </summary>
    public static class ExcelImport
    {
        // Feste Positionen in jeder Excel-Datei (alle Dateien sind gleich aufgebaut)
        const string ZelleNachname = "B3";
        const string ZelleVorname = "B4";
        const int ErsteDatenzeile = 7;

        const int SpalteDatum = 1;        // A
        const int SpalteTaetigkeit = 2;   // B
        const int SpalteArbeitszeit = 3;  // C
        // Spalte D "Zeit (h)" wird bewusst NICHT gelesen: sie ist in den Dateien
        // teilweise falsch und lässt sich aus Beginn/Ende selbst berechnen.
        const int SpalteVorgesetzter = 5; // E

        /// <summary>
        /// Sucht alle Dateien homeoffice_*.xlsx bzw. homeoffice-*.xlsx im angegebenen Ordner.
        /// Nach "homeoffice" muss ein Unterstrich oder Bindestrich folgen, danach ist
        /// beides gemischt erlaubt (z. B. "Homeoffice-Mustermann_Max_1.xlsx").
        /// Groß-/Kleinschreibung spielt keine Rolle.
        /// </summary>
        public static string[] DateienSuchen(string ordner)
        {
            // Excel-Sperrdateien heißen "~$homeoffice_..." und passen daher nicht auf das Muster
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

        /// <summary>
        /// Liest alle Einträge aus einer Excel-Datei.
        /// </summary>
        public static List<Eintrag> DateiLesen(string pfad)
        {
            List<Eintrag> eintraege = new List<Eintrag>();

            // FileShare.ReadWrite erlaubt das Lesen, auch wenn die Datei in Excel geöffnet ist
            using (FileStream stream = new FileStream(pfad, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (XLWorkbook mappe = new XLWorkbook(stream))
            {
                IXLWorksheet blatt = mappe.Worksheet(1);

                // Name und Vorname stehen im Kopf der Datei (nicht aus dem Dateinamen nehmen!)
                string nachname = blatt.Cell(ZelleNachname).GetFormattedString().Trim();
                string vorname = blatt.Cell(ZelleVorname).GetFormattedString().Trim();
                if (string.IsNullOrWhiteSpace(nachname) || string.IsNullOrWhiteSpace(vorname))
                {
                    throw new FormatException("Name oder Vorname fehlt (Zellen " + ZelleNachname + "/" + ZelleVorname + ").");
                }

                int letzteZeile = blatt.LastRowUsed()?.RowNumber() ?? 0;
                for (int zeile = ErsteDatenzeile; zeile <= letzteZeile; zeile++)
                {
                    IXLCell zelleDatum = blatt.Cell(zeile, SpalteDatum);
                    string taetigkeit = blatt.Cell(zeile, SpalteTaetigkeit).GetFormattedString().Trim();
                    string arbeitszeit = blatt.Cell(zeile, SpalteArbeitszeit).GetFormattedString().Trim();
                    string vorgesetzter = blatt.Cell(zeile, SpalteVorgesetzter).GetFormattedString().Trim();

                    // Komplett leere Zeilen (auch mit Leerzeichen) überspringen statt abzubrechen
                    if (string.IsNullOrWhiteSpace(zelleDatum.GetFormattedString()) &&
                        taetigkeit.Length == 0 && arbeitszeit.Length == 0 && vorgesetzter.Length == 0)
                    {
                        continue;
                    }

                    if (taetigkeit.Length == 0 || vorgesetzter.Length == 0)
                    {
                        throw new FormatException("Tätigkeit oder Vorgesetzter fehlt in Zeile " + zeile + ".");
                    }

                    Eintrag e = new Eintrag();
                    e.Nachname = nachname;
                    e.Vorname = vorname;
                    e.Datum = DatumLesen(zelleDatum);
                    e.Taetigkeit = taetigkeit;
                    e.Vorgesetzter = vorgesetzter;

                    ZeitHelfer.ZeitspanneLesen(arbeitszeit, out e.Beginn, out e.Ende);
                    e.Taetigkeit = blatt.Cell(zeile, SpalteTaetigkeit).GetFormattedString().Trim();
                    e.Vorgesetzter = blatt.Cell(zeile, SpalteVorgesetzter).GetFormattedString().Trim();

                    try
                    {
                        e.Datum = DatumLesen(blatt.Cell(zeile, SpalteDatum));
                        // Arbeitszeit als Text lesen: egal ob die Zelle als Text oder als
                        // Uhrzeit formatiert ist, der Inhalt "8:00 - 12:00" ist immer Text.
                        string arbeitszeit = blatt.Cell(zeile, SpalteArbeitszeit).GetString();
                        ZeitHelfer.ZeitspanneLesen(arbeitszeit, out e.Beginn, out e.Ende);
                    }
                    catch (FormatException ex)
                    {
                        // Zeilennummer mitgeben, damit man den Fehler in Excel schnell findet
                        throw new FormatException("Zeile " + zeile + ": " + ex.Message);
                    }

                    eintraege.Add(e);
                }
            }

            return eintraege;
        }

        // Erlaubte Schreibweisen, wenn das Datum als Text in der Zelle steht
        // ("d.M." deckt auch "01.09." ab)
        static readonly string[] Datumsformate = { "d.M.yyyy", "d.M.yy" };

        /// <summary>
        /// Das Datum steht meist als echtes Excel-Datum in der Zelle,
        /// zur Sicherheit wird auch Text wie "01.09.2024", "1.9.2024" oder "01.09.24" verstanden.
        /// </summary>
        static DateTime DatumLesen(IXLCell zelle)
        {
            if (zelle.DataType == XLDataType.DateTime)
            {
                return zelle.GetDateTime().Date;
            }
            if (zelle.DataType == XLDataType.Number)
            {
                // Excel speichert Datumswerte intern als Zahl (Tage seit 1900)
                return DateTime.FromOADate(zelle.GetDouble()).Date;
            }
            return DateTime.ParseExact(zelle.GetFormattedString().Trim(), "d.M.yyyy",
                                       CultureInfo.InvariantCulture);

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
