namespace Homeoffice
{
    public class Eintrag
    {
        public string Nachname;
        public string Vorname;
        public DateTime Datum;
        public string Taetigkeit;
        public TimeSpan Beginn;
        public TimeSpan Ende;
        public string Vorgesetzter;

        public int DauerMinuten
        {
            get { return (int)(Ende - Beginn).TotalMinutes; }
        }
    }
}
