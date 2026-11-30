using System.Data.SQLite;
using ClosedXML.Excel;
using Homeoffice;

int fehler = 0;
int bestanden = 0;

void Pruefe(bool ok, string name)
{
    if (ok)
    {
        bestanden++;
    }
    else
    {
        fehler++;
        Console.WriteLine("FEHLER: " + name);
    }
}

void PruefeFehler<TException>(Action aktion, string name) where TException : Exception
{
    try
    {
        aktion();
        Pruefe(false, name + " (keine Exception)");
    }
    catch (TException)
    {
        Pruefe(true, name);
    }
}

string AusgabeErfassen(Action aktion)
{
    TextWriter vorher = Console.Out;
    using (StringWriter puffer = new StringWriter())
    {
        Console.SetOut(puffer);
        try { aktion(); }
        finally { Console.SetOut(vorher); }
        return puffer.ToString();
    }
}

// 1. ZeitHelfer
ZeitHelfer.ZeitspanneLesen("13:00 - 16:30", out TimeSpan b1, out TimeSpan e1);
Pruefe(b1 == new TimeSpan(13, 0, 0) && e1 == new TimeSpan(16, 30, 0), "Zeitspanne normal");

ZeitHelfer.ZeitspanneLesen("8-12:00", out TimeSpan b2, out TimeSpan e2);
Pruefe(b2 == new TimeSpan(8, 0, 0) && e2 == new TimeSpan(12, 0, 0), "Stunde ohne Minuten");

ZeitHelfer.ZeitspanneLesen("15:00-13:00", out TimeSpan b3, out TimeSpan e3);
Pruefe(b3 == new TimeSpan(13, 0, 0) && e3 == new TimeSpan(15, 0, 0), "Vertauschte Zeiten");

ZeitHelfer.ZeitspanneLesen("8.30 \u2013 12", out TimeSpan b4, out TimeSpan e4);
Pruefe(b4 == new TimeSpan(8, 30, 0) && e4 == new TimeSpan(12, 0, 0), "Punkt-Format und Halbgeviertstrich");

ZeitHelfer.ZeitspanneLesen("9:00 \u2014 11:00", out TimeSpan b5, out TimeSpan e5);
Pruefe(b5 == new TimeSpan(9, 0, 0) && e5 == new TimeSpan(11, 0, 0), "Geviertstrich");

PruefeFehler<FormatException>(() => ZeitHelfer.ZeitspanneLesen("13:00", out _, out _), "Ungültige Zeitspanne");
Pruefe(ZeitHelfer.MinutenAlsText(255) == "4:15", "MinutenAlsText 4:15");
Pruefe(ZeitHelfer.MinutenAlsText(1785) == "29:45", "MinutenAlsText 29:45");

// 2. ExcelImport: Testdaten + Randfälle
string testdatenOrdner = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "testdaten"));
string[] testDateien = ExcelImport.DateienSuchen(testdatenOrdner);
Pruefe(testDateien.Length == 8, "8 Excel-Dateien in testdaten/");

List<Eintrag> alleTestEintraege = new List<Eintrag>();
foreach (string datei in testDateien)
{
    alleTestEintraege.AddRange(ExcelImport.DateiLesen(datei, out _));
}
Pruefe(alleTestEintraege.Count == 30, "30 Zeilen aus testdaten/ gelesen");

// Semikolon im Ordnernamen testet gleichzeitig SQLiteConnectionStringBuilder
string tempOrdner = Path.Combine(Path.GetTempPath(), "homeoffice_test;semikolon_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempOrdner);
try
{
    // Leerzeile dazwischen, Leerzeichen darunter, einstelliges Text-Datum, Halbgeviertstrich
    string randfallDatei = Path.Combine(tempOrdner, "homeoffice_Randfall_1.xlsx");
    using (XLWorkbook wb = new XLWorkbook())
    {
        IXLWorksheet ws = wb.AddWorksheet("Tabelle1");
        ws.Cell("B3").Value = "Tester";
        ws.Cell("B4").Value = "Tina";
        ws.Cell("A7").Value = "1.9.2024";
        ws.Cell("B7").Value = "Test A";
        ws.Cell("C7").Value = "8:00 \u2013 10:00";
        ws.Cell("E7").Value = "Chef";
        // Zeile 8 bewusst leer
        ws.Cell("A9").Value = new DateTime(2024, 9, 2);
        ws.Cell("B9").Value = "Test B";
        ws.Cell("C9").Value = "14:00 - 11:00";
        ws.Cell("E9").Value = "Chef";
        ws.Cell("A10").Value = "   "; // Leerzeichen darf Datei nicht abbrechen
        wb.SaveAs(randfallDatei);
    }

    // Datei gleichzeitig offen halten (simuliert geöffnetes Excel unter Windows)
    using (FileStream sperre = new FileStream(randfallDatei, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
    {
        List<Eintrag> randEintraege = ExcelImport.DateiLesen(randfallDatei, out _);
        Pruefe(randEintraege.Count == 2, "Leerzeile, Leerzeichen, offene Datei und 1.9.2024 gelesen");
        Pruefe(randEintraege[0].Datum == new DateTime(2024, 9, 1) && randEintraege[0].DauerMinuten == 120, "Zeile 1 korrekt");
        Pruefe(randEintraege[1].Datum == new DateTime(2024, 9, 2) && randEintraege[1].DauerMinuten == 180, "Zeile nach Leerzeile korrekt");
    }

    // Fehlender Name muss abgewiesen werden
    string ohneNameDatei = Path.Combine(tempOrdner, "homeoffice_OhneName_1.xlsx");
    using (XLWorkbook wb = new XLWorkbook())
    {
        IXLWorksheet ws = wb.AddWorksheet("Tabelle1");
        ws.Cell("B4").Value = "Tina";
        ws.Cell("A7").Value = "01.09.2024";
        ws.Cell("B7").Value = "Test";
        ws.Cell("C7").Value = "8-10";
        ws.Cell("E7").Value = "Chef";
        wb.SaveAs(ohneNameDatei);
    }
    PruefeFehler<FormatException>(() => ExcelImport.DateiLesen(ohneNameDatei, out _), "Fehlender Nachname abgelehnt");

    // Fehlerhafte Zeilen (Tätigkeit fehlt, 24:00) werden übersprungen, die gültige Zeile bleibt
    string ohneTaetigkeitDatei = Path.Combine(tempOrdner, "homeoffice_OhneTaetigkeit_1.xlsx");
    using (XLWorkbook wb = new XLWorkbook())
    {
        IXLWorksheet ws = wb.AddWorksheet("Tabelle1");
        ws.Cell("B3").Value = "Tester";
        ws.Cell("B4").Value = "Tina";
        ws.Cell("A7").Value = "01.09.2024";
        ws.Cell("C7").Value = "8-10";
        ws.Cell("E7").Value = "Chef";
        ws.Cell("A8").Value = "02.09.2024";
        ws.Cell("B8").Value = "Test";
        ws.Cell("C8").Value = "8:00 - 24:00";
        ws.Cell("E8").Value = "Chef";
        ws.Cell("A9").Value = "03.09.2024";
        ws.Cell("B9").Value = "Test";
        ws.Cell("C9").Value = "8-10";
        ws.Cell("E9").Value = "Chef";
        wb.SaveAs(ohneTaetigkeitDatei);
    }
    List<Eintrag> gueltige = ExcelImport.DateiLesen(ohneTaetigkeitDatei, out List<string> zeilenFehler);
    Pruefe(gueltige.Count == 1 && gueltige[0].Datum == new DateTime(2024, 9, 3) && zeilenFehler.Count == 2,
           "Fehlerhafte Zeilen übersprungen, gültige Zeile gelesen");

    // 3. Datenbank-End-to-End (System.Data.SQLite.Core bringt native DLL nur für Windows mit)
    try
    {
        using (SQLiteConnection verbindung = Datenbank.Oeffnen(tempOrdner))
        {
            int neu = 0;
            int doubletten = 0;
            using (SQLiteTransaction tx = verbindung.BeginTransaction())
            {
                foreach (Eintrag e in alleTestEintraege)
                {
                    if (Datenbank.EintragSpeichern(verbindung, tx, e)) neu++;
                    else doubletten++;
                }
                tx.Commit();
            }
            Pruefe(neu == 18 && doubletten == 12, "Erstimport: 18 neu, 12 Doubletten");

            int neu2 = 0;
            using (SQLiteTransaction tx = verbindung.BeginTransaction())
            {
                foreach (Eintrag e in alleTestEintraege)
                {
                    if (Datenbank.EintragSpeichern(verbindung, tx, e)) neu2++;
                }
                tx.Commit();
            }
            Pruefe(neu2 == 0, "Zweitimport: 0 neu");

            // Andere Groß-/Kleinschreibung ist derselbe Mitarbeiter und damit eine Doublette
            Eintrag klein = alleTestEintraege[0];
            klein.Nachname = klein.Nachname.ToLower();
            klein.Taetigkeit = klein.Taetigkeit.ToUpper();
            bool kleinNeu;
            using (SQLiteTransaction tx = verbindung.BeginTransaction())
            {
                kleinNeu = Datenbank.EintragSpeichern(verbindung, tx, klein);
                tx.Commit();
            }
            Pruefe(!kleinNeu, "Groß-/Kleinschreibung: Doublette erkannt");

            string countAusgabe = AusgabeErfassen(() => Datenbank.AnzahlAnzeigen(verbindung));
            Pruefe(countAusgabe.Contains("18"), "/count zeigt 18");

            string maxAusgabe = AusgabeErfassen(() => Datenbank.MaximumAnzeigen(verbindung));
            Pruefe(maxAusgabe.Contains("8:00 h") && maxAusgabe.Contains("03.09.2024") && maxAusgabe.Contains("Schröder"), "/max korrekt");

            string timeAusgabe = AusgabeErfassen(() => Datenbank.ZeitJeMitarbeiterAnzeigen(verbindung));
            Pruefe(timeAusgabe.Contains("9:30") && timeAusgabe.Contains("29:45") && timeAusgabe.Contains("13:30") && timeAusgabe.Contains("11:00"), "/time Summen korrekt");
        }
        // Pool leeren, damit Windows die .db-Datei vor Directory.Delete freigibt
        SQLiteConnection.ClearAllPools();
    }
    catch (DllNotFoundException) when (!OperatingSystem.IsWindows())
    {
        Console.WriteLine("Hinweis: SQLite-Tests übersprungen (System.Data.SQLite.Core benötigt Windows).");
    }
}
finally
{
    if (Directory.Exists(tempOrdner))
    {
        Directory.Delete(tempOrdner, true);
    }
}

Console.WriteLine("Tests bestanden: " + bestanden + ", fehlgeschlagen: " + fehler);
return fehler > 0 ? 1 : 0;
