using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>Remembers that the player was told the story of the toy workshop.</summary>
    public static class ToyStoryProgress
    {
        public const string ToldKey = "GravityPuzzle.ToyStory.Told.v1";

        public static bool IsTold => PlayerPrefs.GetInt(ToldKey, 0) != 0;

        public static void SaveTold()
        {
            PlayerPrefs.SetInt(ToldKey, 1);
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            PlayerPrefs.DeleteKey(ToldKey);
            PlayerPrefs.Save();
        }
    }
}
