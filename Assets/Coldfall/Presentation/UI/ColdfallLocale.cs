using UnityEngine;

namespace Coldfall.Presentation
{
    public enum ColdfallLanguage
    {
        Turkish = 0,
        English = 1,
    }

    /// <summary>
    /// Minimal zero-dependency TR/EN localization table persisted in PlayerPrefs.
    /// </summary>
    public static class ColdfallLocale
    {
        private const string PrefKey = "coldfall_lang";
        private static ColdfallLanguage? _current;

        public static ColdfallLanguage Current
        {
            get
            {
                if (!_current.HasValue)
                {
                    _current = (ColdfallLanguage)PlayerPrefs.GetInt(PrefKey, (int)ColdfallLanguage.Turkish);
                }

                return _current.Value;
            }
            set
            {
                _current = value;
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static bool IsTR => Current == ColdfallLanguage.Turkish;

        public static void Toggle() =>
            Current = IsTR ? ColdfallLanguage.English : ColdfallLanguage.Turkish;

        public static string T(string tr, string en) => IsTR ? tr : en;

        public static string Season(bool isWinter) =>
            isWinter ? T("KIŞ", "WINTER") : T("SONBAHAR", "AUTUMN");

        public static string TraitName(Sim.StartingTrait t) => t switch
        {
            Sim.StartingTrait.Carpenter => T("Marangoz (Marangozluk Sv 2)", "Carpenter (Carpentry Lv 2)"),
            Sim.StartingTrait.Nurse => T("Hemşire (İlk Yardım Sv 2)", "Nurse (First Aid Lv 2)"),
            Sim.StartingTrait.LineCook => T("Aşçı (Yemek Sv 2)", "Line Cook (Cooking Lv 2)"),
            Sim.StartingTrait.Hunter => T("Avcı (Doğa Sv 2)", "Hunter (Outdoorsman Lv 2)"),
            _ => T("Sıradan biri (her yerde +%10 pratik)", "Nothing in particular (+10% practice everywhere)"),
        };

        public static string WeaponName(int slot) => slot switch
        {
            0 => T("Levye", "Crowbar"),
            1 => T("Balta", "Hatchet"),
            2 => T("Bıçak", "Knife"),
            3 => T("Pompalı", "Shotgun"),
            _ => string.Empty,
        };
    }
}
