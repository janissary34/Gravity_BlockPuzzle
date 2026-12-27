using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>Remembers that the player went through the Home tutorial.</summary>
    public static class HomeTutorialProgress
    {
        public const string FinishedKey = "GravityPuzzle.HomeTutorial.Finished.v1";

        public static bool IsFinished => PlayerPrefs.GetInt(FinishedKey, 0) != 0;

        public static void SaveFinished()
        {
            PlayerPrefs.SetInt(FinishedKey, 1);
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            PlayerPrefs.DeleteKey(FinishedKey);
            PlayerPrefs.Save();
        }
    }
}
