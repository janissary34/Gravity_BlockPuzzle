using System;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Silences the speakers while tests run in a batch-mode Editor. Audio sources
    /// still play, so sound timing tests are unaffected. Unity saves its mute switch
    /// in the preferences shared by every Editor on the machine, so the saved value is
    /// put back right after muting; otherwise the desktop Editor would start muted.
    /// </summary>
    [InitializeOnLoad]
    internal static class BatchTestAudioMute
    {
        private const string MutePreferenceKey = "AudioMasterMute";

        static BatchTestAudioMute()
        {
            // The desktop Editor's asset import workers are batch-mode processes too.
            if (!Application.isBatchMode || Array.IndexOf(Environment.GetCommandLineArgs(), "-runTests") < 0)
                return;

            Mute();
            EditorApplication.playModeStateChanged += _ => Mute();
        }

        private static void Mute()
        {
            bool savedMute = EditorPrefs.GetBool(MutePreferenceKey, false);
            EditorUtility.audioMasterMute = true;
            EditorPrefs.SetBool(MutePreferenceKey, savedMute);
        }
    }
}
