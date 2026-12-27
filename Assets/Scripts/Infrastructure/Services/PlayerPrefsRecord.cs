using System;
using UnityEngine;

namespace GravityPuzzle.Infrastructure.Services
{
    /// <summary>One saved state as JSON in PlayerPrefs. An unreadable record starts over with a warning.</summary>
    internal static class PlayerPrefsRecord
    {
        public static T Load<T>(string key) where T : struct
        {
            string json = PlayerPrefs.GetString(key, string.Empty);
            if (string.IsNullOrEmpty(json))
                return default;

            try
            {
                return JsonUtility.FromJson<T>(json);
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[PlayerPrefs] '{key}' could not be read and starts over: {exception.Message}");
                return default;
            }
        }

        public static void Save<T>(string key, T state) where T : struct
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(state));
            PlayerPrefs.Save();
        }
    }
}
