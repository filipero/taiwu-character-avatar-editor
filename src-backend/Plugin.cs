using System;
using System.IO;
using HarmonyLib;
using TaiwuModdingLib.Core.Plugin;
using GameData.Common;
using GameData.Domains.Character;
using GameData.Domains.Character.AvatarSystem;

namespace CharacterAvatarEditorButtonBackend
{
    // Separate log file from the frontend mod's, since this runs in a different process.
    internal static class FileLog
    {
        private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "CharacterAvatarEditorButtonBackend.log");

        internal static void Write(string message)
        {
            try
            {
                File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch
            {
                // best effort only
            }
        }
    }

    [PluginConfig("CharacterAvatarEditorButtonBackend", "filipero", "1.0.0")]
    public class CharacterAvatarEditorButtonBackendPlugin : TaiwuRemakePlugin
    {
        private Harmony? _harmony;

        public override void OnModSettingUpdate()
        {
        }

        public override void Initialize()
        {
            try
            {
                _harmony = new Harmony("com.filipero.characteravatareditorbuttonbackend");
                _harmony.PatchAll(typeof(CharacterAvatarEditorButtonBackendPlugin).Assembly);
                FileLog.Write("Backend plugin loaded.");
            }
            catch (Exception ex)
            {
                FileLog.Write("PatchAll failed: " + ex);
            }
        }

        public override void Dispose()
        {
            _harmony?.UnpatchSelf();
        }
    }

    // CharacterDomain.CharacterShaveAvatar implements the real barbershop mechanic: a random
    // success chance based on the cutter's Life Skill Attainment #5 (hairdressing skill),
    // roughly (40 + skill/5)%. On failure the appearance change is silently discarded — only
    // alertness/relation penalties and a "bad haircut" life-record entry are applied instead.
    // That's correct behavior for a real in-universe barber visit, but our mod's "cutter" is
    // just an arbitrary stand-in character with no relevant skill, so most saves were failing
    // this roll — the exact "randomly fails, repeating eventually works" pattern observed.
    // This bypasses the roll (and all the favorability/alertness/life-record side effects
    // meant for a genuine barber interaction) and applies the requested appearance directly,
    // which is what a mod-based direct editor should do.
    [HarmonyPatch(typeof(CharacterDomain), "CharacterShaveAvatar")]
    internal static class CharacterDomain_CharacterShaveAvatar_Patch
    {
        [HarmonyPrefix]
        internal static bool Prefix(CharacterDomain __instance, DataContext context, int cutterCharId, int shaveCharId, AvatarData shaveResult, ref bool __result)
        {
            try
            {
                if (!__instance.TryGetElement_Objects(shaveCharId, out var target))
                {
                    FileLog.Write("CharacterShaveAvatar bypass: target character " + shaveCharId + " not found.");
                    __result = false;
                    return false;
                }

                target.SetAvatar(shaveResult, context);
                FileLog.Write("CharacterShaveAvatar bypass: applied directly to character " + shaveCharId + ", skipped barber skill roll (cutterCharId=" + cutterCharId + ").");
                __result = true;
                return false; // skip the original method (RNG roll + side effects) entirely
            }
            catch (Exception ex)
            {
                FileLog.Write("CharacterShaveAvatar bypass failed, falling back to original behavior: " + ex);
                return true; // let the original method run so we degrade to prior (flaky) behavior, not total failure
            }
        }
    }
}
