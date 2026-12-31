using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 练习场自定义卡库本地完整文件持久化器（纯 Core，可单测验证只读文件防回滚与子目录隔离）：
    ///   - 独立存放在 CardDiy/ArenaCardDiy/ 子目录，避免与 CardDiy/ 根目录的「导入最新 JSON」互相选中；
    ///   - 主文件写入失败（如只读/被占用）时自动落盘完整恢复副本（.recovery.json），不丢任何卡牌；
    ///   - 重启加载时按时间戳与恢复副本优先策略选择最新有效完整存档，彻底杜绝编辑回滚。
    /// </summary>
    public static class LocalLibraryStore
    {
        public const string SubDirectoryName = "ArenaCardDiy";
        public const string PrimaryFileName = "arena_playable_library.json";
        public const string RecoveryFileName = "arena_playable_library.recovery.json";
        public const string RecoveryPrefix = "arena_playable_library.recovery.";

        public static string ResolveAutoSaveDirectory(string rootDir)
        {
            return Path.Combine(rootDir ?? "", SubDirectoryName);
        }

        public static string ResolvePrimaryPath(string rootDir)
        {
            return Path.Combine(ResolveAutoSaveDirectory(rootDir), PrimaryFileName);
        }

        public static string ResolveRecoveryPath(string rootDir)
        {
            return Path.Combine(ResolveAutoSaveDirectory(rootDir), RecoveryFileName);
        }

        public static string ResolveLegacyPath(string rootDir)
        {
            return Path.Combine(rootDir ?? "", PrimaryFileName);
        }

        public static bool TrySave(
            string rootDir,
            string json,
            out string savedPath,
            out bool usedRecovery,
            out string error)
        {
            savedPath = null;
            usedRecovery = false;
            error = null;
            if (string.IsNullOrEmpty(rootDir))
            {
                error = "存档根目录为空";
                return false;
            }

            string subDir = ResolveAutoSaveDirectory(rootDir);
            try
            {
                if (!Directory.Exists(subDir)) Directory.CreateDirectory(subDir);
            }
            catch (Exception ex)
            {
                error = "创建自动存档目录失败：" + ex.Message;
                return false;
            }

            string payload = json ?? "";
            string primaryPath = ResolvePrimaryPath(rootDir);
            string primaryErr = null;
            if (TryWriteAtomic(primaryPath, payload, out primaryErr))
            {
                CleanupRecoveryFiles(subDir);
                savedPath = primaryPath;
                return true;
            }

            // 主文件写入失败（例如只读或被其他进程占用）：写入独立恢复副本，确保完整卡库可无损恢复
            string recoveryPath = ResolveRecoveryPath(rootDir);
            string recoveryErr;
            if (TryWriteAtomic(recoveryPath, payload, out recoveryErr))
            {
                savedPath = recoveryPath;
                usedRecovery = true;
                error = primaryErr;
                return true;
            }

            string stampedName = RecoveryPrefix + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + ".json";
            string stampedPath = Path.Combine(subDir, stampedName);
            string stampedErr;
            if (TryWriteAtomic(stampedPath, payload, out stampedErr))
            {
                savedPath = stampedPath;
                usedRecovery = true;
                error = primaryErr;
                return true;
            }

            error = "主存档失败(" + (primaryErr ?? "") + ")，恢复副本也失败(" + (stampedErr ?? recoveryErr ?? "") + ")";
            return false;
        }

        public static bool TryLoadNewest(
            string rootDir,
            out string json,
            out string loadedPath,
            out long loadedUtcTicks)
        {
            json = null;
            loadedPath = null;
            loadedUtcTicks = 0L;
            if (string.IsNullOrEmpty(rootDir)) return false;

            string subDir = ResolveAutoSaveDirectory(rootDir);
            string primaryPath = ResolvePrimaryPath(rootDir);
            string bestJson = null;
            string bestPath = null;
            long bestTicks = -1L;
            bool bestIsRecovery = false;

            if (Directory.Exists(subDir))
            {
                TryConsiderCandidate(primaryPath, false, ref bestJson, ref bestPath, ref bestTicks, ref bestIsRecovery);
                TryConsiderCandidate(ResolveRecoveryPath(rootDir), true, ref bestJson, ref bestPath, ref bestTicks, ref bestIsRecovery);
                try
                {
                    string[] extra = Directory.GetFiles(subDir, RecoveryPrefix + "*.json");
                    if (extra != null)
                    {
                        for (int i = 0; i < extra.Length; i++)
                        {
                            TryConsiderCandidate(extra[i], true, ref bestJson, ref bestPath, ref bestTicks, ref bestIsRecovery);
                        }
                    }
                }
                catch (Exception) { }
            }

            // 兼容旧版（v0.7.1 及以前）留在根目录的 arena_playable_library.json
            if (bestJson == null)
            {
                TryConsiderCandidate(ResolveLegacyPath(rootDir), false, ref bestJson, ref bestPath, ref bestTicks, ref bestIsRecovery);
            }

            if (bestJson == null) return false;
            json = bestJson;
            loadedPath = bestPath;
            loadedUtcTicks = bestTicks > 0L ? bestTicks : 0L;
            return true;
        }

        static void TryConsiderCandidate(
            string path,
            bool isRecovery,
            ref string bestJson,
            ref string bestPath,
            ref long bestTicks,
            ref bool bestIsRecovery)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
                PlayableJsonImportResult check = PlayableCardJson.Deserialize(text);
                if (!check.Ok) return;

                long ticks = File.GetLastWriteTimeUtc(path).Ticks;
                bool take = false;
                if (bestJson == null)
                {
                    take = true;
                }
                else if (ticks > bestTicks)
                {
                    take = true;
                }
                else if (ticks == bestTicks && isRecovery && !bestIsRecovery)
                {
                    // 同一时间粒度内，恢复副本仅在主文件写入失败时留存，优先采用恢复副本
                    take = true;
                }

                if (take)
                {
                    bestJson = text;
                    bestPath = path;
                    bestTicks = ticks;
                    bestIsRecovery = isRecovery;
                }
            }
            catch (Exception) { }
        }

        static bool TryWriteAtomic(string targetPath, string content, out string error)
        {
            error = null;
            string tmpPath = targetPath + ".tmp";
            try
            {
                File.WriteAllText(tmpPath, content ?? "", Encoding.UTF8);
                File.Copy(tmpPath, targetPath, true);
                try { File.Delete(tmpPath); } catch (Exception) { }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch (Exception) { }
                return false;
            }
        }

        static void CleanupRecoveryFiles(string subDir)
        {
            try
            {
                string fixedRec = Path.Combine(subDir, RecoveryFileName);
                if (File.Exists(fixedRec)) File.Delete(fixedRec);
            }
            catch (Exception) { }

            try
            {
                string[] extras = Directory.GetFiles(subDir, RecoveryPrefix + "*.json");
                if (extras != null)
                {
                    for (int i = 0; i < extras.Length; i++)
                    {
                        try { File.Delete(extras[i]); } catch (Exception) { }
                    }
                }
            }
            catch (Exception) { }
        }
    }
}
