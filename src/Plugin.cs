using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using TaiwuModdingLib.Core.Plugin;
using UnityEngine;
using UnityEngine.UI;
using Game.Views.CharacterMenu;
using Game.Views.SectInteract;
using Game.Views.NewGame;
using GameData.Domains.Character.Display;
using GameData.Domains.Character.AvatarSystem;
using GameData.Domains.Character.AvatarSystem.AvatarRes;
using FrameWork;

namespace CharacterAvatarEditorButton
{
    // Plain-file logging that bypasses UnityEngine.Debug entirely, since it's unclear whether
    // this mod host routes Debug.Log output anywhere reliable. Logs to %TEMP% rather than a
    // fixed install path, since that's guaranteed writable regardless of where the game/mod are
    // installed.
    //
    // IMPORTANT: the frontend process runs on Mono, not full .NET/CoreCLR. Never use string
    // interpolation ($"...") anywhere in the frontend mod (src/) — the Roslyn compiler lowers it
    // to System.Runtime.CompilerServices.DefaultInterpolatedStringHandler, a type Mono's BCL
    // doesn't have, and the resulting TypeLoadException crashes the whole plugin on load. Use
    // string concatenation (+) instead. (The backend mod, src-backend/, runs on real .NET 8 and
    // isn't affected, but keeps the same style for consistency.)
    internal static class FileLog
    {
        private static readonly string LogPath = Path.Combine(Path.GetTempPath(), "CharacterAvatarEditorButton.log");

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

    [PluginConfig("CharacterAvatarEditorButton", "filipero", "1.0.0")]
    public class CharacterAvatarEditorButtonPlugin : TaiwuRemakePlugin
    {
        private Harmony? _harmony;

        public override void OnModSettingUpdate()
        {
        }

        public override void Initialize()
        {
            try
            {
                _harmony = new Harmony("com.filipero.characteravatareditorbutton");
                _harmony.PatchAll(typeof(CharacterAvatarEditorButtonPlugin).Assembly);
                FileLog.Write("Frontend plugin loaded.");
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

    // Adds a small "Edit" button anchored to the character portrait on the character page
    // (ViewCharacterMenuInfo). Clicking it opens the game's own polished avatar editor screen
    // (UIElement.EditAvatar, backed by ViewSwapSoulEditAvatar — the same reusable editor the
    // "swap soul" feature uses) pre-loaded with the character's current appearance, and persists
    // the result via CharacterShaveAvatar — the same backend call the game's real barbershop
    // feature uses. See src-backend/Plugin.cs for why a companion backend patch is required for
    // saves to actually stick.
    // The panel's OnInit only runs once per panel lifetime; browsing between the player's own
    // Taiwu character and companions/NPCs within the same panel instance instead goes through
    // RefreshAll (confirmed by decompiling ViewCharacterMenuInfo: it's what re-runs
    // RefreshFollowButton/RefreshLoveAndHateButtonInfos/RefreshAvatar/RefreshTaiwuOnlyContent
    // etc. on every character switch). A button injected once in OnInit and left alone therefore
    // persists across switches regardless of context — which is exactly why a button anchored to
    // characterCircle showed up on both the player's own page and the companion/relation page:
    // it's the same GameObject the whole time, just sometimes drawn under whatever that other
    // context conditionally shows around it. Patching RefreshAll too lets the button's presence
    // and style adapt on every switch instead of only at first creation.
    [HarmonyPatch(typeof(ViewCharacterMenuInfo), "OnInit")]
    internal static class ViewCharacterMenuInfo_OnInit_Patch
    {
        [HarmonyPostfix]
        internal static void Postfix(ViewCharacterMenuInfo __instance)
        {
            ViewCharacterMenuInfo_RefreshAll_Patch.InjectButtons(__instance);
        }
    }

    [HarmonyPatch(typeof(ViewCharacterMenuInfo), "RefreshAll")]
    internal static class ViewCharacterMenuInfo_RefreshAll_Patch
    {
        [HarmonyPostfix]
        internal static void Postfix(ViewCharacterMenuInfo __instance)
        {
            InjectButtons(__instance);
        }

        private const string StandaloneButtonName = "EditAppearanceButton_Mod";
        private const string RowButtonName = "EditAppearanceRowButton_Mod";

        internal static void InjectButtons(ViewCharacterMenuInfo instance)
        {
            try
            {
                // The player's own character page has no Follow/Love/Enemy row at all (you can't
                // have a relation with yourself) — only companions/NPCs do — so there's no
                // existing button family to match there and the standalone corner button is kept
                // for that case. Whichever one doesn't apply to the character currently being
                // viewed is deactivated rather than destroyed, so switching back and forth doesn't
                // repeatedly recreate either.
                bool isTaiwu = instance.CharacterMenu.CurrentCharacterIsTaiwu;

                var standalone = EnsureStandaloneButton(instance);
                if (standalone != null) standalone.SetActive(isTaiwu);

                var row = EnsureRowButton(instance);
                if (row != null) row.SetActive(!isTaiwu);
            }
            catch (Exception ex)
            {
                FileLog.Write("Failed to inject Edit Appearance button(s): " + ex);
            }
        }

        private static GameObject? EnsureStandaloneButton(ViewCharacterMenuInfo instance)
        {
            var circleField = AccessTools.Field(typeof(ViewCharacterMenuInfo), "characterCircle");
            var circle = circleField?.GetValue(instance) as Component;
            if (circle == null)
            {
                FileLog.Write("characterCircle field not found (game version mismatch?).");
                return null;
            }

            var existing = circle.transform.Find(StandaloneButtonName);
            if (existing != null) return existing.gameObject;

            var buttonGO = new GameObject(StandaloneButtonName, typeof(RectTransform), typeof(Image), typeof(Button));
            // A fresh GameObject defaults to Unity's "Default" layer; matching the parent's layer
            // is required for the button to actually receive clicks (rendering doesn't care, but
            // the UI raycaster's event camera is filtered to a specific layer).
            buttonGO.layer = circle.gameObject.layer;
            buttonGO.transform.SetParent(circle.transform, worldPositionStays: false);

            // Anchored to the bottom-right corner of the portrait's own rect, so it lands
            // correctly regardless of the portrait's absolute size/position.
            var rect = (RectTransform)buttonGO.transform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(64f, 28f);
            rect.anchoredPosition = new Vector2(-10f, 10f);
            buttonGO.transform.SetAsLastSibling();

            var buttonCanvas = buttonGO.AddComponent<Canvas>();
            buttonCanvas.overrideSorting = true;
            buttonCanvas.sortingOrder = 100;
            buttonGO.AddComponent<GraphicRaycaster>();

            var image = buttonGO.GetComponent<Image>();
            image.color = new Color(0.15f, 0.15f, 0.18f, 0.92f);
            image.raycastTarget = true;

            var button = buttonGO.GetComponent<Button>();
            button.targetGraphic = image;
            button.interactable = true;
            button.onClick.AddListener(() => OnEditAppearanceClicked(instance));

            var labelGO = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGO.layer = buttonGO.layer;
            labelGO.transform.SetParent(buttonGO.transform, worldPositionStays: false);
            var labelRect = (RectTransform)labelGO.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var label = labelGO.GetComponent<Text>();
            label.text = "Edit";
            label.font = Font.CreateDynamicFontFromOSFont("Arial", 14);
            label.fontSize = 14;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;

            return buttonGO;
        }

        // Clones the existing followButton so the Edit button inherits the same circular chrome
        // as Follow/Love/Enemy and sits as a genuine member of that row — which sidesteps the
        // cross-container draw-order problem entirely, since it's now a real sibling in the same
        // correctly-layered container instead of something layered in from characterCircle.
        private static GameObject? EnsureRowButton(ViewCharacterMenuInfo instance)
        {
            var followField = AccessTools.Field(typeof(ViewCharacterMenuInfo), "followButton");
            var loveField = AccessTools.Field(typeof(ViewCharacterMenuInfo), "loveButton");
            var hateField = AccessTools.Field(typeof(ViewCharacterMenuInfo), "hateButton");
            var followBtn = followField?.GetValue(instance) as Button;
            var loveBtn = loveField?.GetValue(instance) as Button;
            var hateBtn = hateField?.GetValue(instance) as Button;
            if (followBtn == null || loveBtn == null || hateBtn == null)
            {
                FileLog.Write("followButton/loveButton/hateButton fields not found (game version mismatch?).");
                return null;
            }

            var container = hateBtn.transform.parent;
            var existing = container.Find(RowButtonName);
            if (existing != null) return existing.gameObject;

            var rowBtnGO = UnityEngine.Object.Instantiate(followBtn.gameObject, container);
            rowBtnGO.name = RowButtonName;
            rowBtnGO.layer = hateBtn.gameObject.layer;

            // Continue the same left-to-right spacing the row already uses, one slot past Enemy,
            // rather than a guessed offset.
            var loveRect = (RectTransform)loveBtn.transform;
            var hateRect = (RectTransform)hateBtn.transform;
            var rowRect = (RectTransform)rowBtnGO.transform;
            var spacing = hateRect.anchoredPosition - loveRect.anchoredPosition;
            rowRect.anchorMin = hateRect.anchorMin;
            rowRect.anchorMax = hateRect.anchorMax;
            rowRect.pivot = hateRect.pivot;
            rowRect.sizeDelta = hateRect.sizeDelta;
            rowRect.anchoredPosition = hateRect.anchoredPosition + spacing;
            rowRect.SetAsLastSibling();

            // Strip whatever icon/selected-state graphics this inherited from followButton — none
            // of it applies to an "Edit" action — and any tooltip behavior tied to Follow's own
            // (unset, on our clone) runtime data.
            foreach (var img in rowBtnGO.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject != rowBtnGO) img.gameObject.SetActive(false);
            }
            var tooltipType = AccessTools.TypeByName("TooltipInvoker");
            if (tooltipType != null)
            {
                var tooltipComponent = rowBtnGO.GetComponent(tooltipType);
                if (tooltipComponent != null) UnityEngine.Object.Destroy(tooltipComponent);
            }

            var rowButton = rowBtnGO.GetComponent<Button>();
            rowButton.onClick = new Button.ButtonClickedEvent();
            rowButton.onClick.AddListener(() => OnEditAppearanceClicked(instance));

            var labelGO = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGO.layer = rowBtnGO.layer;
            labelGO.transform.SetParent(rowBtnGO.transform, worldPositionStays: false);
            var labelRect = (RectTransform)labelGO.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            var label = labelGO.GetComponent<Text>();
            label.text = "Edit";
            label.font = Font.CreateDynamicFontFromOSFont("Arial", 13);
            label.fontSize = 13;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;

            return rowBtnGO;
        }

        private static void OnEditAppearanceClicked(ViewCharacterMenuInfo instance)
        {
            try
            {
                var charId = instance.CharacterMenu.CurCharacterId;
                if (charId < 0) return;

                var displayDataField = AccessTools.Field(typeof(ViewCharacterMenuInfo), "_characterMenuInfoDisplayData");
                var displayData = displayDataField?.GetValue(instance);
                if (displayData == null)
                {
                    FileLog.Write("No character display data loaded yet.");
                    return;
                }

                var characterDisplayDataField = AccessTools.Field(displayData.GetType(), "CharacterDisplayData");
                var characterDisplayData = characterDisplayDataField?.GetValue(displayData);
                var avatarRelatedDataField = characterDisplayData != null
                    ? AccessTools.Field(characterDisplayData.GetType(), "AvatarRelatedData")
                    : null;
                var avatarRelatedData = avatarRelatedDataField?.GetValue(characterDisplayData) as AvatarRelatedData;

                if (avatarRelatedData == null || avatarRelatedData.AvatarData == null)
                {
                    FileLog.Write("Character has no avatar data available to edit.");
                    return;
                }

                var avatarData = avatarRelatedData.AvatarData;
                sbyte gender = (sbyte)(avatarData.AvatarId % 2);
                short age = avatarRelatedData.DisplayAge;

                var argumentBox = EasyPool.Get<ArgumentBox>();
                argumentBox.Set("Gender", gender);
                argumentBox.Set("TransGender", false);
                argumentBox.Set("Age", age);
                argumentBox.SetObject("AvatarData", avatarData);
                argumentBox.SetObject("RandomAvatarHandler", (Func<AvatarData>)(() =>
                {
                    // Invoked later, whenever the player clicks Random inside the now-open
                    // editor — grab that live instance's current (possibly already edited) data
                    // at that time, not the snapshot captured when we opened it.
                    var editorInstance = UnityEngine.Object.FindObjectOfType<ViewSwapSoulEditAvatar>();
                    return GenerateRandomAvatarData(editorInstance?.GetCurrentAvatarData())!;
                }));
                argumentBox.SetObject("OnEditComplete", (Action<AvatarData>)(edited =>
                {
                    try
                    {
                        // "edited" is the same live object reference as the editor's own internal
                        // avatar data (the game hands it to us directly, not a copy), and the
                        // panel may reset/pool that object shortly after invoking this callback.
                        // Snapshot it into a fresh copy so nothing later can change what we send.
                        var snapshot = new AvatarData();
                        snapshot.Copy(edited);

                        // CharacterShaveAvatar's backend also updates a cutter<->target favorability
                        // relation as a side effect (a barber gaining rapport with their client). When
                        // cutterCharId == shaveCharId (self-edit) that relation write collides with
                        // itself and crashes the backend, since a barber NPC is never the same
                        // character as the customer in normal play. Use the player's own Taiwu
                        // character as the "cutter" when editing someone else; when editing the
                        // player's own character, fall back to any other real roster character.
                        var taiwuCharId = SingletonObject.getInstance<BasicGameData>().TaiwuCharId;
                        var cutterCharId = (taiwuCharId != charId) ? taiwuCharId : FindAnyOtherCharacterId(instance, charId);

                        GameData.Domains.Character.CharacterDomainMethod.Call.CharacterShaveAvatar(0, cutterCharId, charId, snapshot);
                        FileLog.Write("Saved appearance for character " + charId + " (cutterCharId=" + cutterCharId + ").");

                        // The game's own appearance-change paths (e.g. changing clothes) notify UI
                        // via the OnChangeCharacterClothing event, which both ViewCharacterMenuInfo
                        // (the main portrait) and ViewCharacterMenu (the character-list sidebar)
                        // already listen for — the correct, native way to propagate an appearance
                        // change. CharacterShaveAvatar is a fire-and-forget IPC call to a separate
                        // backend process, so a short delay first gives it time to actually land.
                        instance.StartCoroutine(DelayedNotifyAppearanceChanged(charId));
                    }
                    catch (Exception ex)
                    {
                        FileLog.Write("OnEditComplete persist failed: " + ex);
                    }
                }));

                UIElement.EditAvatar.SetOnInitArgs(argumentBox);
                UIManager.Instance.MaskUI(UIElement.EditAvatar);
            }
            catch (Exception ex)
            {
                FileLog.Write("OnEditAppearanceClicked failed: " + ex);
            }
        }

        private static IEnumerator DelayedNotifyAppearanceChanged(int charId)
        {
            yield return new WaitForSeconds(1.5f);
            var argBox = EasyPool.Get<ArgumentBox>();
            argBox.Set("CharacterId", charId);
            GEvent.OnEvent(UiEvents.OnChangeCharacterClothing, argBox);
        }

        // The real editor's Random button does nothing unless a "RandomAvatarHandler" delegate is
        // supplied in the ArgumentBox — this mirrors the same AvatarGroup-based valid-id lookup
        // the game's own GM debug tooling (GMCheckAvatarState) uses, picking a random valid id per
        // category.
        private static AvatarData? GenerateRandomAvatarData(AvatarData? current)
        {
            if (current == null) return null;
            try
            {
                var result = new AvatarData();
                result.Copy(current);

                var avatarManager = SingletonObject.getInstance<AvatarManager>();
                var group = avatarManager.GetAvatarGroup(result.AvatarId);
                if (group == null) return result;

                RandomizeField(group.Hair1Res?.Select(r => r.Id).ToList(), v => result.FrontHairId = v);
                RandomizeField(group.Hair2Res?.Select(r => r.Id).ToList(), v => result.BackHairId = v);
                RandomizeField(group.EyeBrowRes?.Select(r => r.Id).ToList(), v => result.EyebrowId = v);
                RandomizeField(group.NoseRes?.Select(r => r.Id).ToList(), v => result.NoseId = v);
                RandomizeField(group.MouthRes?.Select(r => r.Id).ToList(), v => result.MouthId = v);
                RandomizeField(group.Beard1Res?.Select(r => r.Id).ToList(), v => result.Beard1Id = v);
                RandomizeField(group.Beard2Res?.Select(r => r.Id).ToList(), v => result.Beard2Id = v);

                return result;
            }
            catch (Exception ex)
            {
                FileLog.Write("GenerateRandomAvatarData failed: " + ex);
                return current;
            }
        }

        private static void RandomizeField(List<short>? validIds, Action<short> assign)
        {
            if (validIds == null || validIds.Count == 0) return;
            var picked = validIds[UnityEngine.Random.Range(0, validIds.Count)];
            assign(picked);
        }

        // Grabs any character id from the roster shown in the character-list sidebar other than
        // excludeCharId, to use as a "cutter" stand-in when editing the player's own character
        // (where the player's own id can't be used as the cutter — see comment at the call site).
        private static int FindAnyOtherCharacterId(ViewCharacterMenuInfo instance, int excludeCharId)
        {
            try
            {
                var listField = AccessTools.Field(typeof(ViewCharacterMenu), "_filteredCharacterDisplayDataList");
                var list = listField?.GetValue(instance.CharacterMenu) as IList;
                if (list == null) return -1;

                foreach (var entry in list)
                {
                    if (entry == null) continue;
                    var idField = AccessTools.Field(entry.GetType(), "CharacterId");
                    if (idField == null) continue;
                    var id = (int)idField.GetValue(entry)!;
                    if (id != excludeCharId) return id;
                }
            }
            catch (Exception ex)
            {
                FileLog.Write("FindAnyOtherCharacterId failed: " + ex);
            }
            return -1;
        }
    }

    // The reused editor screen (ViewSwapSoulEditAvatar) doesn't expose a gender toggle or the
    // live charm/attractiveness rating that the character-creation flow shows, since neither is
    // relevant to its original "swap soul into an existing body" purpose. Both are driven by
    // plain public methods on AvatarData/CommonUtils, so this injects a small overlay for them,
    // positioned via percentage-based anchors (as a fraction of the panel) so placement holds up
    // regardless of the panel's actual pixel dimensions.
    [HarmonyPatch(typeof(ViewSwapSoulEditAvatar), "OnInit")]
    internal static class ViewSwapSoulEditAvatar_OnInit_Patch
    {
        private const string OverlayName = "GenderCharmOverlay_Mod";

        [HarmonyPostfix]
        internal static void Postfix(ViewSwapSoulEditAvatar __instance)
        {
            try
            {
                InjectOverlay(__instance);
            }
            catch (Exception ex)
            {
                FileLog.Write("Failed to inject gender/charm overlay: " + ex);
            }
        }

        private static void InjectOverlay(ViewSwapSoulEditAvatar instance)
        {
            var container = instance.transform;

            var existing = container.Find(OverlayName);
            if (existing != null)
            {
                existing.gameObject.SetActive(true);
                var existingUpdater = existing.GetComponent<CharmLabelUpdater>();
                if (existingUpdater != null) existingUpdater.Target = instance;
                return;
            }

            // Clone the panel's own "RandomButton" for the gender toggle instead of building a
            // button from scratch — this inherits the real button background/border/font so it
            // looks native. Its own icon (dice) is stripped below since it's misleading on a
            // gender toggle; the background chrome is what we actually want to inherit.
            var randomButton = FindDeep(instance.transform, "RandomButton");
            if (randomButton == null)
            {
                FileLog.Write("RandomButton not found; cannot clone a styled button for gender toggle.");
                return;
            }

            var layer = instance.gameObject.layer;

            var genderBtnGO = UnityEngine.Object.Instantiate(randomButton.gameObject, container);
            genderBtnGO.name = OverlayName;
            genderBtnGO.layer = layer;
            var genderRect = (RectTransform)genderBtnGO.transform;
            genderRect.anchorMin = new Vector2(0.370f, 0.577f);
            genderRect.anchorMax = new Vector2(0.410f, 0.649f);
            genderRect.offsetMin = Vector2.zero;
            genderRect.offsetMax = Vector2.zero;
            genderRect.SetAsLastSibling();

            var genderButton = genderBtnGO.GetComponent<Button>();
            genderButton.onClick = new Button.ButtonClickedEvent();

            var genderLabel = FindLabel(genderBtnGO.transform);

            foreach (var img in genderBtnGO.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject != genderBtnGO) img.gameObject.SetActive(false);
            }

            // Charm rating: a plain TextMeshProUGUI cloned from any existing label in this panel,
            // so it inherits the game's own font/style instead of a generic one.
            var referenceTmp = instance.GetComponentInChildren<TMPro.TextMeshProUGUI>(includeInactive: true);
            var charmLabelGO = new GameObject("CharmLabel", typeof(RectTransform));
            charmLabelGO.layer = layer;
            charmLabelGO.transform.SetParent(container, worldPositionStays: false);
            var charmRect = (RectTransform)charmLabelGO.transform;
            charmRect.anchorMin = new Vector2(0.10f, 0.177f);
            charmRect.anchorMax = new Vector2(0.335f, 0.239f);
            charmRect.offsetMin = Vector2.zero;
            charmRect.offsetMax = Vector2.zero;
            charmRect.SetAsLastSibling();

            TMPro.TextMeshProUGUI charmTmp;
            if (referenceTmp != null)
            {
                var charmGO = UnityEngine.Object.Instantiate(referenceTmp.gameObject, charmLabelGO.transform);
                charmGO.name = "CharmText";
                charmGO.layer = layer;
                var cgRect = (RectTransform)charmGO.transform;
                cgRect.anchorMin = Vector2.zero;
                cgRect.anchorMax = Vector2.one;
                cgRect.offsetMin = Vector2.zero;
                cgRect.offsetMax = Vector2.zero;
                charmTmp = charmGO.GetComponent<TMPro.TextMeshProUGUI>();
                charmTmp.alignment = TMPro.TextAlignmentOptions.Midline;
                charmTmp.raycastTarget = false;
            }
            else
            {
                // Fallback in case no TMP label exists anywhere in the panel: plain legacy Text.
                charmTmp = null!;
                var legacyGO = new GameObject("CharmText", typeof(RectTransform), typeof(Text));
                legacyGO.layer = layer;
                legacyGO.transform.SetParent(charmLabelGO.transform, worldPositionStays: false);
                var lRect = (RectTransform)legacyGO.transform;
                lRect.anchorMin = Vector2.zero;
                lRect.anchorMax = Vector2.one;
                lRect.offsetMin = Vector2.zero;
                lRect.offsetMax = Vector2.zero;
                var legacyText = legacyGO.GetComponent<Text>();
                legacyText.font = Font.CreateDynamicFontFromOSFont("Arial", 14);
                legacyText.alignment = TextAnchor.MiddleCenter;
                legacyText.color = Color.white;
                legacyText.raycastTarget = false;
            }

            genderButton.onClick.AddListener(() =>
            {
                try
                {
                    var data = instance.GetCurrentAvatarData();
                    if (data == null) return;
                    sbyte newGender = (sbyte)(1 - data.Gender);
                    data.ChangeGender(newGender);

                    // Mirrors what the character-creation flow does after a gender change: beard
                    // availability depends on gender+age, so it needs re-evaluating too, not just
                    // a plain re-render.
                    instance.RefreshHairTabsIfNeeded();
                    instance.RefreshAvatar();

                    // Each sub-page (Hair/Face/etc.) only re-validates its own option grid against
                    // the current AvatarData in OnEnable() — i.e. when the player switches into
                    // that tab. If gender changes while a tab is already open, that tab's grid is
                    // left showing stale, wrong-gender options, and editing further on it can
                    // write invalid part ids for the new gender. Force the currently-visible
                    // sub-page to refresh immediately so this can't happen for the open tab.
                    var currentSubPageField = AccessTools.Field(typeof(ViewSwapSoulEditAvatar), "_currentActiveSubPage");
                    var currentSubPage = currentSubPageField?.GetValue(instance) as NewGameSubPageAvatarPageBase;
                    currentSubPage?.UpdateUI();

                    UpdateLabels(instance, genderLabel, charmTmp);
                }
                catch (Exception ex)
                {
                    FileLog.Write("Gender toggle failed: " + ex);
                }
            });

            var updater = genderBtnGO.AddComponent<CharmLabelUpdater>();
            updater.Target = instance;
            updater.GenderLabel = genderLabel;
            updater.CharmLabel = charmTmp;

            UpdateLabels(instance, genderLabel, charmTmp);
        }

        // Unity's Transform.Find only searches direct children; this walks the whole subtree.
        private static Transform? FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static TMPro.TextMeshProUGUI? FindLabel(Transform root)
        {
            return root.GetComponentInChildren<TMPro.TextMeshProUGUI>(includeInactive: true);
        }

        internal static void UpdateLabels(ViewSwapSoulEditAvatar instance, TMPro.TextMeshProUGUI? genderLabel, TMPro.TextMeshProUGUI? charmLabel)
        {
            var data = instance.GetCurrentAvatarData();
            if (data == null) return;

            if (genderLabel != null) genderLabel.text = (data.Gender == 1) ? "Male" : "Female";

            if (charmLabel != null)
            {
                var age = instance.GetAge();
                var charm = data.GetCharm(age, data.ClothDisplayId);
                var charmText = CommonUtils.GetCharmLevelText(charm, data.Gender, age, data.ClothDisplayId);
                charmLabel.text = "Charm: " + charmText + " (" + charm + ")";
            }
        }
    }

    // Polls the avatar editor's current data once per frame to keep the charm rating live while
    // the player steps through hair/face/etc options — those changes don't route through any
    // single hookable event, so periodic refresh is the simplest reliable option.
    internal class CharmLabelUpdater : MonoBehaviour
    {
        internal ViewSwapSoulEditAvatar? Target;
        internal TMPro.TextMeshProUGUI? GenderLabel;
        internal TMPro.TextMeshProUGUI? CharmLabel;

        private void Update()
        {
            if (Target == null) return;
            try
            {
                ViewSwapSoulEditAvatar_OnInit_Patch.UpdateLabels(Target, GenderLabel, CharmLabel);
            }
            catch
            {
                // best effort only; avoid spamming the log every frame on failure
            }
        }
    }
}
