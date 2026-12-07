using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Renames campaign level assets to match their play order: the level at
    /// sequence index i becomes CampaignFolder/Level{i + 1}.asset. Moves keep
    /// GUIDs, so the sequence and every other reference stay intact. Level
    /// assets left in the campaign folder that are no longer in the sequence are
    /// moved to UnusedFolder so they cannot block a target name.
    /// </summary>
    public static class CampaignLevelRenamer
    {
        public const string SequencePath = "Assets/Resources/LevelSequence.asset";
        public const string CampaignFolder = "Assets/Levels/Campaign";
        public const string UnusedFolder = "Assets/Levels/CampaignUnused";
        private const string TemporaryPrefix = "__renaming_";

        [MenuItem("Gravity Puzzle/Level Authoring/Rename Campaign Levels By Play Order")]
        public static void RenameFromMenu()
        {
            GravityLevelSequence sequence = AssetDatabase.LoadAssetAtPath<GravityLevelSequence>(SequencePath);
            if (sequence == null)
            {
                Debug.LogError($"[CampaignLevelRenamer] {SequencePath} is missing.");
                return;
            }

            Rename(sequence, true);
        }

        public static void Rename(GravityLevelSequence sequence, bool askForConfirmation)
        {
            if (!TryCollectLevels(sequence, out List<string> levelPaths))
                return;

            List<int> pending = new List<int>();
            for (int index = 0; index < levelPaths.Count; index++)
            {
                if (levelPaths[index] != TargetPath(index))
                    pending.Add(index);
            }

            List<string> strays = FindCampaignAssetsOutsideSequence(levelPaths);
            if (pending.Count == 0 && strays.Count == 0)
            {
                Debug.Log($"[CampaignLevelRenamer] All {levelPaths.Count} campaign levels already match their play order.");
                return;
            }

            if (askForConfirmation && !EditorUtility.DisplayDialog(
                    "Rename Campaign Levels",
                    $"{pending.Count} level asset(s) will be renamed to match the play order in {CampaignFolder}." +
                    (strays.Count > 0 ? $"\n{strays.Count} asset(s) no longer in the sequence will move to {UnusedFolder}." : string.Empty) +
                    "\n\nGUIDs and references are kept.",
                    "Rename",
                    "Cancel"))
            {
                return;
            }

            EnsureFolder(CampaignFolder);
            StringBuilder errors = new StringBuilder();
            MoveStrays(strays, errors);

            // Two passes so a level can take a name another level is leaving.
            Dictionary<int, string> temporaryPaths = new Dictionary<int, string>(pending.Count);
            foreach (int index in pending)
            {
                string guid = AssetDatabase.AssetPathToGUID(levelPaths[index]);
                string temporaryPath = $"{CampaignFolder}/{TemporaryPrefix}{guid}.asset";
                if (TryMove(levelPaths[index], temporaryPath, errors))
                    temporaryPaths.Add(index, temporaryPath);
            }

            int renamed = 0;
            foreach (KeyValuePair<int, string> entry in temporaryPaths)
            {
                string targetPath = TargetPath(entry.Key);
                if (!TryMove(entry.Value, targetPath, errors))
                    continue;

                SyncMainObjectName(targetPath);
                renamed++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (errors.Length > 0)
                Debug.LogError($"[CampaignLevelRenamer] Renamed {renamed} of {pending.Count} level(s) with errors:\n{errors}");
            else
                Debug.Log($"[CampaignLevelRenamer] Renamed {renamed} level(s); moved {strays.Count} unused asset(s) to {UnusedFolder}.");
        }

        private static bool TryCollectLevels(GravityLevelSequence sequence, out List<string> levelPaths)
        {
            levelPaths = new List<string>(sequence.levels.Count);
            HashSet<GravityLevelDefinition> seen = new HashSet<GravityLevelDefinition>();
            for (int index = 0; index < sequence.levels.Count; index++)
            {
                GravityLevelDefinition level = sequence.levels[index];
                if (level == null)
                {
                    Debug.LogError($"[CampaignLevelRenamer] Level {index + 1} in the sequence is empty. Nothing was renamed.", sequence);
                    return false;
                }

                if (!seen.Add(level))
                {
                    Debug.LogError($"[CampaignLevelRenamer] {level.name} appears more than once in the sequence. Nothing was renamed.", level);
                    return false;
                }

                levelPaths.Add(AssetDatabase.GetAssetPath(level));
            }

            return true;
        }

        private static List<string> FindCampaignAssetsOutsideSequence(List<string> levelPaths)
        {
            HashSet<string> inSequence = new HashSet<string>(levelPaths);
            List<string> strays = new List<string>();
            if (!AssetDatabase.IsValidFolder(CampaignFolder))
                return strays;

            foreach (string guid in AssetDatabase.FindAssets($"t:{nameof(GravityLevelDefinition)}", new[] { CampaignFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!inSequence.Contains(path))
                    strays.Add(path);
            }

            return strays;
        }

        private static void MoveStrays(List<string> strays, StringBuilder errors)
        {
            if (strays.Count == 0)
                return;

            EnsureFolder(UnusedFolder);
            foreach (string path in strays)
            {
                string fileName = System.IO.Path.GetFileName(path);
                string targetPath = AssetDatabase.GenerateUniqueAssetPath($"{UnusedFolder}/{fileName}");
                TryMove(path, targetPath, errors);
                SyncMainObjectName(targetPath);
            }
        }

        private static bool TryMove(string fromPath, string toPath, StringBuilder errors)
        {
            string error = AssetDatabase.MoveAsset(fromPath, toPath);
            if (string.IsNullOrEmpty(error))
                return true;

            errors.AppendLine($"{fromPath} -> {toPath}: {error}");
            return false;
        }

        private static void SyncMainObjectName(string path)
        {
            Object asset = AssetDatabase.LoadMainAssetAtPath(path);
            string fileName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (asset == null || asset.name == fileName)
                return;

            asset.name = fileName;
            EditorUtility.SetDirty(asset);
        }

        private static string TargetPath(int sequenceIndex)
        {
            return $"{CampaignFolder}/Level{sequenceIndex + 1}.asset";
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;

            string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }
    }
}
