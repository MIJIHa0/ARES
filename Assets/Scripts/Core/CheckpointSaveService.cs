#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using UnityEngine;

namespace EpochOfWar.Core
{
    [Serializable]
    public sealed class CheckpointSaveData
    {
        public int schemaVersion = 1;
        public string stageId;
        public string fieldInstance;
        public string lastCheckpointId;
        public float respawnX;
        public float respawnY;
        public string[] litCheckpointIds = Array.Empty<string>();
        public int heroHp;
        public int heroMaxHp;
        public int heroArrows = -1; // Missing in older saves. Zero is an empty quiver.
        public int fervorPoints;
        public int gold;
        public string meleeWeaponId;
        public int meleeUpgradeLevel;
        public string rangedWeaponId;
        public string savedAtUtc;
    }

    public sealed class CheckpointSaveService
    {
        private static readonly object FileLock = new object();
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        private readonly string filePath;

        public CheckpointSaveService(string filePath = null)
        {
            this.filePath = Path.GetFullPath(filePath ?? RunStateService.Active?.CheckpointPath ??
                DefaultPath(GameDataLoader.UsesPreviewSave));
        }

        internal static string DefaultPath(bool preview) => Path.Combine(Application.persistentDataPath,
            preview ? "epoch_of_war_preview_checkpoint.json" : "epoch_of_war_checkpoint.json");

        internal static void Clear(string path)
        {
            try { new CheckpointSaveService(path).DeleteSave(); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException ||
                error is NotSupportedException || error is SecurityException || error is ArgumentException)
            {
                Debug.LogWarning($"Could not clear checkpoint: {error.Message}");
            }
        }

        public void Save(CheckpointSaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            lock (FileLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                string temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    data.savedAtUtc = DateTime.UtcNow.ToString("O");
                    File.WriteAllText(temporaryPath, JsonUtility.ToJson(data, true), Utf8);
                    if (File.Exists(filePath))
                        File.Replace(temporaryPath, filePath, null);
                    else
                        File.Move(temporaryPath, filePath);
                }
                finally
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        public bool TryLoad(out CheckpointSaveData data)
        {
            data = null;
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(filePath))
                        return false;

                    var loaded = new CheckpointSaveData { schemaVersion = 0 };
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(filePath, Utf8), loaded);
                    if (loaded.schemaVersion != 1 || !float.IsFinite(loaded.respawnX) || !float.IsFinite(loaded.respawnY))
                        return false;

                    loaded.litCheckpointIds ??= Array.Empty<string>();
                    data = loaded;
                    return true;
                }
                catch (Exception exception) when (exception is IOException || exception is ArgumentException ||
                    exception is UnauthorizedAccessException || exception is NotSupportedException ||
                    exception is SecurityException)
                {
                    return false;
                }
            }
        }

        public bool IsCheckpointLit(CheckpointSaveData data, string checkpointId)
        {
            return !string.IsNullOrEmpty(checkpointId) && data?.litCheckpointIds != null &&
                Array.IndexOf(data.litCheckpointIds, checkpointId) >= 0;
        }

        public void MarkCheckpointLit(CheckpointSaveData data, string checkpointId, string stageId, Vector2 respawnPos)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(checkpointId))
                throw new ArgumentException("A checkpoint ID is required.", nameof(checkpointId));

            var litIds = new List<string>();
            if (data.litCheckpointIds != null)
            {
                foreach (string id in data.litCheckpointIds)
                {
                    if (!string.IsNullOrEmpty(id) && !litIds.Contains(id))
                        litIds.Add(id);
                }
            }

            if (!litIds.Contains(checkpointId))
                litIds.Add(checkpointId);

            data.litCheckpointIds = litIds.ToArray();
            data.stageId = stageId;
            data.lastCheckpointId = checkpointId;
            data.respawnX = respawnPos.x;
            data.respawnY = respawnPos.y;
        }

        public void DeleteSave()
        {
            lock (FileLock)
                File.Delete(filePath);
        }
    }
}
