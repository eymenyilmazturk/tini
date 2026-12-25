using System.Globalization;

namespace Tini
{
    // Both languages sit side by side where the text is used: L.T("Türkçe", "English").
    static class L
    {
        static readonly bool systemTr =
            CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "tr" || CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
        public static bool Tr
        {
            get
            {
                string l = Store.Current.Lang;
                return l == "tr" || l != "en" && systemTr;
            }
        }
        public static string T(string tr, string en)
        {
            return Tr ? tr : en;
        }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Tr ? "tr-TR" : "en-US"); } }
        public static string Pct(double v)
        {
            string n = System.Math.Round(v * 100).ToString("0");
            return Tr ? "%" + n : n + "%";
        }
    }
}
