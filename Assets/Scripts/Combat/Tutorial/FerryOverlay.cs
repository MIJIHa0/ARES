using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using EpochOfWar.Core;

namespace EpochOfWar.Combat
{
    public partial class FerryDirector
    {
        static readonly string[] Goals={
            "追上信使|Catch the courier","登上矮台|Land on the low deck","跳过断层，登上高台|Jump to the high deck",
            "穿过薄木板，在下方落地|Drop through the thin deck","在旗边接过军令|Take the dispatch by the flag",
            "用连段末击打中木箱|Land the final combo hit","跳劈吊靶|Hit the suspended crate in the air",
            "避开矛兵前刺，趁收招冲刺反击|Bait the thrust, evade and dash into the opening",
            "用百夫长重矛远刺木箱|Hit the crate from range with the pilum",
            "从左侧试探盾牌|Test the shield from the left","绕到右侧，向左背击|Move behind the shield and strike left",
            "平射前方木箱|Shoot the crate straight ahead","回到身后箭篓补箭|Refill at the quiver behind you",
            "瞄准高处吊锅|Aim at the hanging cauldron","点燃渡口雕像|Light the statue","再次交互，查看庇护所|Inspect the sanctuary",
            "射断对岸白绳|Shoot the white rope","走过吊桥|Cross the bridge","打木箱积攒战意，再止伤|Build fervor at the crate and heal",
            "向右呼叫战船齐射|Call a volley on the eastern target","到营地药箱使用止血膏|Use salve at the camp chest",
            "向右前往终试，旗前可整备|Head east for the trial or rest at the flag","点亮对岸烽火|Light the far beacon","行军桌|Campaign table"
        };
        static readonly string[] Keys={
            "D  /  →","Space  ↑","D  +  Space   ·   长按 / Hold","S  /  ↓","F","J   ›   J   ›   J",
            "Space  +  J","A  ←    ·    Shift / K  →","Tab  × 2    ·    J    (2.5–4 m)","J","D  →    ·    A  +  J",
            "U","A  ←    ·    F","按住右键瞄准，松开发射|Hold RMB to aim, release to shoot","F","F","U  /  RMB","D  →",
            "J   × 3    ·    Q","J   × 3    ·    E  →","1","F   /   D  →","清守军、击败精英、射白绳、到火盆按 F|Defeat guards and elite, shoot rope, press F at beacon",""
        };
        string L(string s)
        {
            int i=s.IndexOf('|');
            return i<0?s:LocalizationService.IsEnglish?s.Substring(i+1):s.Substring(0,i);
        }

        // ---------- Forged Bronze / Deep Slate / Warm Parchment Gold palette ----------
        static readonly Color ColObsidian = new Color32(26, 21, 27, 246);
        static readonly Color ColObsidianDeep = new Color32(16, 12, 18, 255);
        static readonly Color ColBronze = new Color32(200, 155, 82, 255);
        static readonly Color ColBronzeDim = new Color32(150, 112, 62, 255);
        static readonly Color ColBronzeBright = new Color32(232, 194, 122, 255);
        static readonly Color ColIvory = new Color32(246, 231, 200, 255);
        static readonly Color ColGold = new Color32(242, 208, 138, 255);
        static readonly Color ColMuted = new Color32(168, 150, 126, 255);
        static readonly Color ColBtnFill = new Color32(43, 32, 38, 255);
        static readonly Color ColBtnFillHover = new Color32(82, 58, 36, 255);
        static readonly Color ColBtnFillPrimary = new Color32(78, 55, 34, 255);
        static readonly Color ColDisabledBorder = new Color32(108, 96, 84, 255);
        static readonly Color ColDisabledFill = new Color32(27, 22, 27, 255);

        sealed class FerryWarningWidget
        {
            public RectTransform Root;
            public RectTransform Bang;
            public RectTransform Bar;
        }

        GameObject overlayCanvasGo;
        Canvas overlayCanvas;
        RectTransform modalRoot, playRoot, markerRoot, signalRoot;
        RectTransform ribbonRect, keyPillRect, activeMarkerRoot;
        RectTransform helpButtonRect, refillRoot;
        Text stepLabel, goalLabel, keyLabel, hintLabel, helpButtonLabel, refillLabel;
        Text activeMarkerText, signalTitle, signalBody;
        readonly List<FerryWarningWidget> warningWidgets = new List<FerryWarningWidget>();

        bool overlayDirty;
        bool modalBuilt;
        Page modalPage;
        int modalStep = -1;
        bool modalEnglish;
        bool lastLanguageEnglish;

        // ---------- UGUI primitives ----------
        RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        void AnchorTop(RectTransform rt, float x, float top, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(x, -top);
            rt.sizeDelta = new Vector2(width, height);
        }

        Image AddImage(RectTransform rt, Color color, bool raycast = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = null;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        Text AddText(RectTransform rt, string content, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool wrap = false)
        {
            var txt = rt.gameObject.AddComponent<Text>();
            txt.font = GameTypography.PixelFont;
            txt.fontSize = size;
            txt.fontStyle = FontStyle.Normal;
            txt.color = color;
            txt.alignment = align;
            txt.text = content ?? "";
            txt.raycastTarget = false;
            txt.supportRichText = true;
            txt.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            GameTypography.ApplyOutlineAndShadow(txt, new Vector2(1.4f, -1.4f), new Vector2(0f, -2f));
            return txt;
        }

        void AddDoubleBorder(RectTransform rt, bool raycast)
        {
            var outer = NewRect("BronzeOuterBorder", rt);
            Stretch(outer);
            AddImage(outer, ColBronze, raycast);
            var gap = NewRect("ObsidianGap", rt);
            Stretch(gap, 2.5f, 2.5f, 2.5f, 2.5f);
            AddImage(gap, ColObsidianDeep, false);
            var line = NewRect("BronzeInnerHairline", rt);
            Stretch(line, 5f, 5f, 5f, 5f);
            AddImage(line, new Color(ColBronzeDim.r, ColBronzeDim.g, ColBronzeDim.b, 0.9f), false);
            var fill = NewRect("ObsidianSlateFill", rt);
            Stretch(fill, 6.5f, 6.5f, 6.5f, 6.5f);
            AddImage(fill, ColObsidian, false);
        }

        RectTransform FramedPanel(Transform parent, float width, float height)
        {
            var rt = NewRect("ForgedBronzePanel", parent);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);

            var shadow = NewRect("PanelShadow", rt);
            Stretch(shadow, -8f, -12f, -8f, -4f);
            AddImage(shadow, new Color(0f, 0f, 0f, 0.42f), false).transform.SetAsFirstSibling();

            AddDoubleBorder(rt, true);

            Vector2[] corners =
            {
                new Vector2(-1f, 1f), new Vector2(1f, 1f),
                new Vector2(-1f, -1f), new Vector2(1f, -1f)
            };
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 corner = corners[i];
                var rivet = NewRect("BronzeRivet", rt);
                rivet.anchorMin = rivet.anchorMax = new Vector2(0.5f + corner.x * 0.5f, 0.5f + corner.y * 0.5f);
                rivet.pivot = new Vector2(0.5f, 0.5f);
                rivet.anchoredPosition = new Vector2(-corner.x * 14f, -corner.y * 14f);
                rivet.sizeDelta = new Vector2(11f, 11f);
                AddImage(rivet, ColBronzeBright, false);
            }
            return rt;
        }

        Button MakeButtonOn(RectTransform rt, string caption, UnityEngine.Events.UnityAction action, bool primary, bool interactable, int fontSize)
        {
            Image border = AddImage(rt, primary ? ColBronzeBright : ColBronze, true);
            var fillRt = NewRect("Fill", rt);
            Stretch(fillRt, 2.5f, 2.5f, 2.5f, 2.5f);
            Image fill = AddImage(fillRt, primary ? ColBtnFillPrimary : ColBtnFill, false);
            var labelRt = NewRect("Label", rt);
            Stretch(labelRt, 10f, 3f, 10f, 3f);
            Text label = AddText(labelRt, L(caption), fontSize, primary ? ColGold : ColIvory, TextAnchor.MiddleCenter, false);

            var button = rt.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = border;
            button.interactable = interactable;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            if (interactable && action != null)
                button.onClick.AddListener(action);

            Color borderNormal = primary ? ColBronzeBright : ColBronze;
            Color fillNormal = primary ? ColBtnFillPrimary : ColBtnFill;
            Color labelNormal = primary ? ColGold : ColIvory;
            if (!interactable)
            {
                borderNormal = ColDisabledBorder;
                fillNormal = ColDisabledFill;
                labelNormal = ColMuted;
                border.color = borderNormal;
                fill.color = fillNormal;
                label.color = labelNormal;
            }

            var trigger = rt.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (!interactable) return;
                border.color = ColIvory;
                fill.color = ColBtnFillHover;
                label.color = new Color32(255, 248, 226, 255);
            });
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ =>
            {
                if (!interactable) return;
                border.color = borderNormal;
                fill.color = fillNormal;
                label.color = labelNormal;
            });
            trigger.triggers.Add(exit);
            return button;
        }

        Button AddButton(RectTransform panel, float top, float width, string caption, UnityEngine.Events.UnityAction action,
            bool primary = false, bool interactable = true, float height = 54f)
        {
            var rt = NewRect("Button_" + panel.childCount, panel);
            AnchorTop(rt, 0f, top, width, height);
            int fontSize = height >= 44f ? 21 : (height >= 34f ? 17 : 16);
            return MakeButtonOn(rt, caption, action, primary, interactable, fontSize);
        }

        float AddButtonRow(RectTransform panel, float top, float width, string caption, UnityEngine.Events.UnityAction action,
            bool primary = false, bool interactable = true)
        {
            AddButton(panel, top, width, caption, action, primary, interactable);
            return top + 64f;
        }

        float AddInfoText(RectTransform panel, float top, float width, string text, int fontSize, Color color,
            TextAnchor align = TextAnchor.MiddleCenter, float height = 0f)
        {
            if (height <= 0f)
            {
                int lines = Mathf.Max(1, text.Split('\n').Length);
                height = lines * (fontSize + 10) + 4f;
            }
            var rt = NewRect("InfoText", panel);
            AnchorTop(rt, 0f, top, width, height);
            AddText(rt, L(text), fontSize, color, align, true);
            return top + height + 8f;
        }

        float BuildModalHeader(RectTransform panel, float width, string title, string subtitle, float subtitleHeight)
        {
            float y = 22f;
            var titleRt = NewRect("Title", panel);
            AnchorTop(titleRt, 0f, y, width - 70f, 46f);
            AddText(titleRt, L(title), 32, ColGold, TextAnchor.MiddleCenter, false);
            y += 50f;

            if (!string.IsNullOrEmpty(subtitle))
            {
                var subRt = NewRect("Subtitle", panel);
                AnchorTop(subRt, 0f, y, width - 76f, subtitleHeight);
                AddText(subRt, L(subtitle), 19, ColIvory, TextAnchor.MiddleCenter, true);
                y += subtitleHeight + 8f;
            }

            var divider = NewRect("BronzeDivider", panel);
            AnchorTop(divider, 0f, y, width - 100f, 2f);
            AddImage(divider, new Color(ColBronze.r, ColBronze.g, ColBronze.b, 0.72f), false);
            y += 18f;
            return y;
        }

        void EnsureOverlayEventSystem()
        {
            var events = EventSystem.current;
            if (events == null) events = FindAnyObjectByType<EventSystem>();
            if (events == null)
            {
                var go = new GameObject("Ferry UI Events", typeof(EventSystem));
                if (go.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(go, gameObject.scene);
                events = go.GetComponent<EventSystem>();
            }
            if (!events.TryGetComponent(out InputSystemUIInputModule module))
                module = events.gameObject.AddComponent<InputSystemUIInputModule>();
            if (events.TryGetComponent(out StandaloneInputModule legacy))
                legacy.enabled = false;
            if (!module.actionsAsset)
                module.AssignDefaultActions();
            module.enabled = true;
        }

        // ---------- Canvas build ----------
        void BuildOverlayUi()
        {
            if (overlayCanvasGo != null) return;
            EnsureOverlayEventSystem();
            overlayCanvasGo = new GameObject("Ferry Forged Bronze UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (overlayCanvasGo.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(overlayCanvasGo, gameObject.scene);
            overlayCanvas = overlayCanvasGo.GetComponent<Canvas>();
            overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            overlayCanvas.sortingOrder = 120;
            overlayCanvas.pixelPerfect = true;
            var scaler = overlayCanvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)overlayCanvasGo.transform;

            modalRoot = NewRect("ModalLayer", root);
            Stretch(modalRoot);
            playRoot = NewRect("PlayHudLayer", root);
            Stretch(playRoot);
            markerRoot = NewRect("WorldMarkerLayer", root);
            Stretch(markerRoot);
            BuildPlayHud(playRoot);
            BuildSignalBanner(root);

            modalRoot.gameObject.SetActive(false);
            markerRoot.gameObject.SetActive(false);
            playRoot.gameObject.SetActive(false);
            overlayDirty = true;
        }

        void BuildPlayHud(RectTransform parent)
        {
            // Top-center compact objective ribbon
            ribbonRect = NewRect("ObjectiveRibbon", parent);
            ribbonRect.anchorMin = ribbonRect.anchorMax = new Vector2(0.5f, 1f);
            ribbonRect.pivot = new Vector2(0.5f, 1f);
            ribbonRect.anchoredPosition = new Vector2(60f, -14f);
            ribbonRect.sizeDelta = new Vector2(660f, 124f);
            AddDoubleBorder(ribbonRect, false);

            var stepRt = NewRect("StepProgress", ribbonRect);
            stepRt.anchorMin = stepRt.anchorMax = new Vector2(0f, 1f);
            stepRt.pivot = new Vector2(0f, 1f);
            stepRt.anchoredPosition = new Vector2(26f, -10f);
            stepRt.sizeDelta = new Vector2(320f, 24f);
            stepLabel = AddText(stepRt, "STEP 01/24", 17, ColBronzeBright, TextAnchor.MiddleLeft, false);

            var goalRt = NewRect("GoalText", ribbonRect);
            AnchorTop(goalRt, 0f, 34f, 620f, 48f);
            goalLabel = AddText(goalRt, "", 20, ColIvory, TextAnchor.MiddleCenter, true);

            keyPillRect = NewRect("KeyCapHintPill", ribbonRect);
            AnchorTop(keyPillRect, 0f, 84f, 620f, 32f);
            AddDoubleBorder(keyPillRect, false);
            var keyTextRt = NewRect("KeyText", keyPillRect);
            Stretch(keyTextRt, 10f, 3f, 10f, 3f);
            keyLabel = AddText(keyTextRt, "", 16, ColGold, TextAnchor.MiddleCenter, false);

            var helpBtn = AddButton(ribbonRect, 118f, 320f, "需要提示？|Need help?", () =>
            {
                if (p == null) return;
                p.assisted = true;
                p.helpedFinal = true;
                p.Save();
                overlayDirty = true;
            }, false, true, 34f);
            helpButtonRect = (RectTransform)helpBtn.transform;
            helpButtonLabel = helpBtn.GetComponentInChildren<Text>(true);
            helpButtonRect.gameObject.SetActive(false);

            // Small top-right hint pill (below HUD language toggle)
            var hintRt = NewRect("TopRightHintPill", parent);
            hintRt.anchorMin = hintRt.anchorMax = new Vector2(1f, 1f);
            hintRt.pivot = new Vector2(1f, 1f);
            hintRt.anchoredPosition = new Vector2(-24f, -64f);
            hintRt.sizeDelta = new Vector2(300f, 34f);
            AddDoubleBorder(hintRt, false);
            var hintTextRt = NewRect("HintText", hintRt);
            Stretch(hintTextRt, 8f, 3f, 8f, 3f);
            hintLabel = AddText(hintTextRt, "[H] 指南  /  [Esc] 菜单", 15, ColIvory, TextAnchor.MiddleCenter, false);

            // Step 19 training refill button
            refillRoot = NewRect("RefillFervorButton", parent);
            refillRoot.anchorMin = refillRoot.anchorMax = new Vector2(1f, 0f);
            refillRoot.pivot = new Vector2(1f, 0f);
            refillRoot.anchoredPosition = new Vector2(-28f, 118f);
            refillRoot.sizeDelta = new Vector2(256f, 54f);
            MakeButtonOn(refillRoot, "训练补给|Refill fervor", () =>
            {
                if (hero != null) hero.Fervor.SetPoints(25);
            }, false, true, 20);
            refillLabel = refillRoot.GetComponentInChildren<Text>(true);
            refillRoot.gameObject.SetActive(false);

            // Active target / courier marker pill
            activeMarkerRoot = NewRect("ActiveMarkerPill", markerRoot);
            activeMarkerRoot.anchorMin = activeMarkerRoot.anchorMax = Vector2.zero;
            activeMarkerRoot.pivot = new Vector2(0.5f, 0.5f);
            activeMarkerRoot.sizeDelta = new Vector2(168f, 44f);
            AddDoubleBorder(activeMarkerRoot, false);
            var markerTextRt = NewRect("MarkerText", activeMarkerRoot);
            Stretch(markerTextRt, 8f, 4f, 8f, 4f);
            activeMarkerText = AddText(markerTextRt, "", 20, ColGold, TextAnchor.MiddleCenter, false);
            activeMarkerRoot.gameObject.SetActive(false);
        }

        void BuildSignalBanner(RectTransform root)
        {
            signalRoot = NewRect("SignalBanner", root);
            Stretch(signalRoot);
            var dim = NewRect("SignalDim", signalRoot);
            Stretch(dim);
            AddImage(dim, new Color(0.02f, 0.015f, 0.025f, 0.58f), true);
            var panel = FramedPanel(signalRoot, 760f, 250f);
            var titleRt = NewRect("SignalTitle", panel);
            AnchorTop(titleRt, 0f, 32f, 680f, 50f);
            signalTitle = AddText(titleRt, "", 32, ColGold, TextAnchor.MiddleCenter, false);
            var div = NewRect("SignalDivider", panel);
            AnchorTop(div, 0f, 92f, 640f, 2f);
            AddImage(div, new Color(ColBronze.r, ColBronze.g, ColBronze.b, 0.75f), false);
            var bodyRt = NewRect("SignalBody", panel);
            AnchorTop(bodyRt, 0f, 114f, 660f, 52f);
            signalBody = AddText(bodyRt, "", 24, ColIvory, TextAnchor.MiddleCenter, false);
            var footerRt = NewRect("SignalFooter", panel);
            AnchorTop(footerRt, 0f, 178f, 640f, 30f);
            AddText(footerRt, "◆  ◆  ◆", 16, ColBronzeDim, TextAnchor.MiddleCenter, false);
            signalRoot.gameObject.SetActive(false);
        }

        // ---------- Modal pages ----------
        void ClearModal()
        {
            if (modalRoot == null) return;
            for (int i = modalRoot.childCount - 1; i >= 0; i--)
            {
                var child = modalRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            modalRoot.gameObject.SetActive(false);
            modalBuilt = false;
            overlayDirty = false;
        }

        void OpenModalShell()
        {
            ClearModal();
            var dim = NewRect("ModalDimBackdrop", modalRoot);
            Stretch(dim);
            AddImage(dim, new Color(0.03f, 0.02f, 0.04f, 0.72f), true);
        }

        void FinishModalPanel(RectTransform panel, float width, float height)
        {
            panel.sizeDelta = new Vector2(width, height);
        }

        void RebuildModalPage(bool english)
        {
            OpenModalShell();
            switch (page)
            {
                case Page.Resume: BuildResumeModal(); break;
                case Page.Help: BuildHelpModal(); break;
                case Page.Journal: BuildJournalModal(); break;
                case Page.Shrine: BuildShrineModal(); break;
                case Page.Camp: BuildPauseModal(true, false); break;
                case Page.Failed: BuildPauseModal(false, true); break;
                case Page.Table: BuildTableModal(); break;
                case Page.Invalid: BuildInvalidModal(); break;
                default: BuildPauseModal(false, false); break;
            }
            modalRoot.gameObject.SetActive(true);
            modalBuilt = true;
            modalPage = page;
            modalStep = Step;
            modalEnglish = english;
            overlayDirty = false;
        }

        void BuildResumeModal()
        {
            const float width = 820f;
            var panel = FramedPanel(modalRoot, width, 120f);
            float y = BuildModalHeader(panel, width, "烽火渡口|Beacon Ferry", Goals[Mathf.Clamp(Step, 0, 23)], 44f);
            float bw = width - 180f;
            y = AddButtonRow(panel, y, bw, "继续训练|Resume training", () => { overlayDirty = true; Begin(); }, true);
            y = AddButtonRow(panel, y, bw, "从头练习（重置训练进度）|Restart training (reset progress)", () => { overlayDirty = true; p = new FerryProgress(); Begin(); });
            y = AddButtonRow(panel, y, bw, "返回原入口|Return", () => Exit());
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildPauseModal(bool camp, bool failed)
        {
            string title = failed ? "军令遗失|Dispatch lost" : camp ? "训练营|Camp" : "训练暂停|Paused";
            float width = camp ? 920f : 820f;
            var panel = FramedPanel(modalRoot, width, 120f);
            float y = BuildModalHeader(panel, width, title, Goals[Mathf.Clamp(Step, 0, 23)], 40f);
            float bw = width - 180f;
            if (!failed)
                y = AddButtonRow(panel, y, bw, "继续|Continue", () => { overlayDirty = true; SetPage(Step == 23 ? Page.Table : Page.Play); }, true);
            if (Step < 23)
                y = AddButtonRow(panel, y, bw, "重试本段|Retry section", () => Retry());
            if (Step == 22)
                y = AddButtonRow(panel, y, bw, "回营补练|Return to camp", () => Revisit(21));
            if (camp)
            {
                var rack = training.Data.Weapons.weapons;
                var w = rack[Mathf.Clamp(rackIndex, 0, rack.Length - 1)];
                string weaponName = LocalizationService.IsEnglish
                    ? (string.IsNullOrEmpty(w.nameEn) ? w.id.Substring(7).Replace('_', ' ') : w.nameEn)
                    : w.nameZh;
                string rackLabel = L("兵器架  |Weapon rack  ") + (rackIndex + 1) + "/" + rack.Length + "    " + weaponName + "    ›";
                y = AddButtonRow(panel, y, bw, rackLabel, () =>
                {
                    rackIndex = (rackIndex + 1) % training.Data.Weapons.weapons.Length;
                    overlayDirty = true;
                });
                y = AddButtonRow(panel, y, bw,
                    tray == 0 ? "甲盘    1 止血膏   2 火瓶   ›|Tray A    1 Salve   2 Fire flask   ›"
                              : "乙盘    1 战意酒   2 烟雾罐   ›|Tray B    1 Draught   2 Smoke   ›",
                    () => { tray = 1 - tray; overlayDirty = true; });
                y = AddButtonRow(panel, y, bw, "借用并试练   /   F 归还|Practice   /   F to return gear", () => { overlayDirty = true; Drill(); });
                y = AddButtonRow(panel, y, bw, "前往终试|Start final trial", () => { SetPage(Page.Play); Place(114f); Advance(); });
            }
            y = AddButtonRow(panel, y, bw, "练习册|Practice record", () => { back = page; SetPage(Page.Journal); });
            y = AddButtonRow(panel, y, bw, "返回原入口|Return to entry", () => Exit());
            y = AddButtonRow(panel, y, bw, "返回主菜单|Main menu", () => Exit(true));
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildHelpModal()
        {
            const float width = 1050f;
            var panel = FramedPanel(modalRoot, width, 120f);
            string subtitle = "A D   ← →     Space / W   ↑     S   ↓     J   ⚔     Shift / K   »     Tab\nU   →     RMB   ◎     F   ◇     1 / 2     Q E R C V     F8   中 / EN";
            float y = BuildModalHeader(panel, width, "操作手册|Controls", subtitle, 88f);
            string body = "J 近战   Shift / K 冲刺攻击   Tab 换武器   U 平射\n右键瞄准   F 交互   1 / 2 道具\nQ 止伤   E 齐射   R 淬火   C 断阵   V 战谕|J melee   Shift / K dash strike   Tab swap   U shoot\nRMB aim   F interact   1 / 2 items\nQ heal   E volley   R enchant   C linebreaker   V edict";
            y = AddInfoText(panel, y, width - 150f, body, 21, ColIvory, TextAnchor.MiddleCenter, 116f);
            y = AddButtonRow(panel, y + 8f, width - 300f, "返回|Back", () => { overlayDirty = true; SetPage(back); }, true);
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildJournalModal()
        {
            const float width = 1120f;
            var panel = FramedPanel(modalRoot, width, 120f);
            int completed = 0;
            for (int i = 0; i < 24; i++)
                if (((p.independent | p.guided) & (1 << i)) != 0) completed++;
            string subtitle = LocalizationService.IsEnglish
                ? "Training Progress: " + completed + " / 24  ·  ✓ Solo  ◇ Assisted"
                : "训练完成度：" + completed + " / 24 项  ·  ✓ 独立完成  ◇ 辅助完成";
            float y = BuildModalHeader(panel, width, "练习册|Practice record", subtitle, 40f);
            for (int i = 0; i < 24; i++)
            {
                bool independent = (p.independent & (1 << i)) != 0;
                bool guided = (p.guided & (1 << i)) != 0;
                string grade = independent ? "✓" : guided ? "◇" : "–";
                Color color = independent ? ColGold : guided ? ColIvory : ColMuted;
                var rowRt = NewRect("Record_" + i, panel);
                int column = i / 12;
                float x = (column == 0 ? -1f : 1f) * (width * 0.25f);
                AnchorTop(rowRt, x, y + (i % 12) * 29f, width * 0.46f, 27f);
                AddText(rowRt, grade + " " + L(Goals[i]), 16, color, TextAnchor.MiddleLeft, false);
            }
            y += 12 * 29f + 12f;
            y = AddButtonRow(panel, y, width - 320f, "返回|Back", () => { overlayDirty = true; SetPage(back); }, true);
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildShrineModal()
        {
            const float width = 860f;
            var panel = FramedPanel(modalRoot, width, 120f);
            bool english = LocalizationService.IsEnglish;
            var meleeData = training?.Data?.Weapons?.weapons?.FirstOrDefault(w => w.id == hero.EquippedMeleeWeaponId);
            string meleeName = meleeData == null ? hero.EquippedMeleeWeaponId
                : (english ? meleeData.nameEn : meleeData.nameZh);
            if (string.IsNullOrEmpty(meleeName)) meleeName = hero.EquippedMeleeWeaponId;
            string stats = english
                ? "HP " + hero.CurrentHp + "/" + hero.MaxHp + "    Arrows " + hero.CurrentArrows + "/" + hero.MaxArrows +
                  "    Fervor " + hero.Fervor.Points + "    Melee " + meleeName
                : "生命 " + hero.CurrentHp + "/" + hero.MaxHp + "    箭 " + hero.CurrentArrows + "/" + hero.MaxArrows +
                  "    战意 " + hero.Fervor.Points + "    近战 " + meleeName;
            string subtitle = stats + "\n" + L("试用装备，离开后归还|Loaned equipment stays here");
            float y = BuildModalHeader(panel, width, "渡口庇护所|Sanctuary", subtitle, 68f);
            float bw = width - 180f;
            y = AddButtonRow(panel, y, bw, "1   休整并保存|1   Rest and save", () => { hero.HealToFull(); hero.RefillArrows(); p.Save(); overlayDirty = true; }, true);
            y = AddButtonRow(panel, y, bw, "2   切换近战|2   Cycle melee", () => { combat.CycleMeleeWeapon(); overlayDirty = true; });
            y = AddButtonRow(panel, y, bw, "3   补满战意|3   Fill fervor", () => { hero.Fervor.SetPoints(100); overlayDirty = true; });
            y = AddButtonRow(panel, y, bw, "4   离开|4   Leave", () => { SetPage(Page.Play); });
            y = AddButtonRow(panel, y, bw, "5   中 / EN", () => { LocalizationService.ToggleLanguage(); overlayDirty = true; });
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildInvalidModal()
        {
            const float width = 820f;
            var panel = FramedPanel(modalRoot, width, 120f);
            float y = BuildModalHeader(panel, width, "烽火渡口|Beacon Ferry",
                "请启用 100 HP Preview 或使用 Windows Trial。|Enable 100 HP Preview or launch Windows Trial.", 44f);
            y = AddButtonRow(panel, y, width - 240f, "返回|Return", () => Exit(), true);
            FinishModalPanel(panel, width, y + 22f);
        }

        void BuildTableModal()
        {
            const float width = 940f;
            var panel = FramedPanel(modalRoot, width, 120f);
            string stats = L("收益仅供训练|Training only") + "     " + p.gold + " G     " + L("硝烟|Smoke") + " " + p.smoke + "/6     " + L("重矛|Pilum") + " +" + p.upgraded;
            string route = L("路线|Route") + "   0   →   1   →   2   →   3   →   5      " + L("当前位置|Position") + "  " + (p.roll == 4 ? 5 : p.roll);
            string subtitle = stats + "\n" + route;
            float y = BuildModalHeader(panel, width, "行军桌   /   演练路线|Campaign table   /   Practice route", subtitle, 68f);
            float bw = width - 180f;

            if (p.finished)
            {
                y = AddInfoText(panel, y + 2f, width - 200f, "军令送达  ·  主路完成|Dispatch delivered  ·  Route complete", 26, ColGold, TextAnchor.MiddleCenter, 46f);
                y = AddButtonRow(panel, y + 4f, bw, "返回原入口|Return to entry", () => Exit(), true);
                y = AddButtonRow(panel, y, bw, "回营补练|Return to camp", () => Revisit(21));
                y = AddButtonRow(panel, y, bw, "重练终试|Repeat final trial", () => Revisit(22));
                y = AddButtonRow(panel, y, bw, "返回主菜单|Main menu", () => Exit(true));
            }
            else if (p.preference < 0)
            {
                y = AddInfoText(panel, y + 2f, width - 190f, "选择优先造访的地点。正式战役只改变分布。|Choose a first stop. Campaign preferences only change the odds.", 20, ColIvory, TextAnchor.MiddleCenter, 46f);
                y = AddButtonRow(panel, y + 4f, bw, "铁匠|Smith", () => { p.preference = 0; p.Save(); overlayDirty = true; }, true);
                y = AddButtonRow(panel, y, bw, "行商|Trader", () => { p.preference = 1; p.Save(); overlayDirty = true; });
                y = AddButtonRow(panel, y, bw, "事件|Event", () => { p.preference = 2; p.Save(); overlayDirty = true; });
            }
            else if (p.upgraded > 0 && !p.checkedGear)
            {
                y = AddButtonRow(panel, y, bw, "查看配装   /   百夫长重矛 +1|Inspect loadout   /   Pilum +1", () => { p.checkedGear = true; p.Save(); overlayDirty = true; }, true);
            }
            else if (shopClosed)
            {
                y = AddButtonRow(panel, y, bw, "重新进入当前节点|Reopen this stop", () => { shopClosed = false; overlayDirty = true; }, true);
            }
            else if (p.resolved < p.roll)
            {
                string[] actions =
                {
                    "收下烽火台战利品    +120 G|Claim beacon reward    +120 G",
                    "强化重矛    −60 G|Upgrade pilum    −60 G",
                    "购买止血膏    −55 G|Buy salve    −55 G",
                    "征用    +70 G    +1 硝烟|Requisition    +70 G    +1 smoke"
                };
                int nodeIndex = Mathf.Clamp(p.Node + 1, 0, actions.Length - 1);
                y = AddButtonRow(panel, y, bw, actions[nodeIndex], () => { p.Resolve(true); p.Save(); overlayDirty = true; }, true);
                if (p.Node == 2)
                    y = AddButtonRow(panel, y, bw, "绕道    −1 硝烟|Detour    −1 smoke", () => { p.Resolve(); p.Save(); overlayDirty = true; });
                y = AddButtonRow(panel, y, bw, "暂时离开|Leave for now", () => { shopClosed = true; overlayDirty = true; });
            }
            else if (p.roll < 4)
            {
                y = AddButtonRow(panel, y, bw, "掷训练骰   /   Space|Roll training die   /   Space", () => Roll(), true);
                y = AddInfoText(panel, y, width - 190f, "演练固定走 1、1、1、2 步。正式战役按权重随机。|Practice moves 1, 1, 1, 2 spaces. Campaign rolls are weighted.", 19, ColIvory, TextAnchor.MiddleCenter, 64f);
            }
            else if (!preview)
            {
                y = AddButtonRow(panel, y, bw, "离店并预览正式路线|Leave and preview the campaign", () => { preview = true; overlayDirty = true; }, true);
            }
            else
            {
                y = AddInfoText(panel, y + 2f, width - 190f, "硝烟满格会触发终战。提前抵达终点也会进入终战流程。|Full smoke forces the final battle. Reaching the destination early also starts the finale.", 21, ColIvory, TextAnchor.MiddleCenter, 76f);
                y = AddButtonRow(panel, y + 4f, bw, "完成主路|Finish training", () => { p.finished = true; p.Mark(); p.Save(); overlayDirty = true; }, true);
            }
            FinishModalPanel(panel, width, y + 22f);
        }

        // ---------- Table actions ----------
        void Roll() { if (p != null && p.Roll()) { p.Save(); overlayDirty = true; } }
        bool shopClosed, preview;
        void Revisit(int step)
        {
            p.step = step; p.beacon = false; p.arrows = 0; p.assisted = p.helpedFinal = false;
            p.anchorHp = 0; p.finished = false; p.roll = 0; p.resolved = 0;
            Retry();
        }

        // ---------- Per-frame overlay refresh ----------
        void UpdateOverlay()
        {
            if (leaving)
            {
                if (overlayCanvasGo) overlayCanvasGo.SetActive(false);
                return;
            }
            if (hero == null) return;
            if (overlayCanvasGo == null) BuildOverlayUi();
            if (!overlayCanvasGo.activeSelf) overlayCanvasGo.SetActive(true);

            bool english = LocalizationService.IsEnglish;
            if (english != lastLanguageEnglish)
            {
                lastLanguageEnglish = english;
                overlayDirty = true;
            }

            bool showSignal = page == Page.Play && signal > 0f;
            bool playVisible = page == Page.Play && !showSignal;

            if (playRoot.gameObject.activeSelf != playVisible)
                playRoot.gameObject.SetActive(playVisible);
            if (signalRoot.gameObject.activeSelf != showSignal)
                signalRoot.gameObject.SetActive(showSignal);

            if (playVisible)
                UpdatePlayHud(english);

            if (showSignal)
            {
                signalTitle.text = L("烽火已燃  ·  战船回应|Signal received");
                signalBody.text = "HP " + hero.CurrentHp + "    " + L("用箭|Arrows") + " " + (p != null ? p.arrows : 0) + "    +120 G";
            }

            UpdateWorldMarkers(playVisible);

            bool wantModal = page != Page.Play && !showSignal;
            if (wantModal)
            {
                if (!modalBuilt || modalPage != page || modalStep != Step || modalEnglish != english || overlayDirty)
                    RebuildModalPage(english);
                if (!modalRoot.gameObject.activeSelf)
                    modalRoot.gameObject.SetActive(true);
            }
            else if (modalBuilt || (modalRoot != null && modalRoot.gameObject.activeSelf))
            {
                ClearModal();
            }
        }

        void UpdatePlayHud(bool english)
        {
            int s = Mathf.Clamp(Step, 0, 23);
            stepLabel.text = "STEP " + (s + 1).ToString("00") + "/24";

            string goal = drilling
                ? L("试用装备   ·   R / C / V   ·   F 归还|Loaned equipment   ·   R / C / V   ·   F to return")
                : L(Goals[s]);
            if (s == 22 && p != null && p.helpedFinal)
                goal = L("先射上方吊锅砸盾兵 → 上高台清弓手 → 斩精英 → 射白绳 → 点烽火|Shoot cauldron above shield → clear scaffold archer → beat elite → cut rope → light beacon");
            else if (s == 22 && X > 146f && T(26).IsAlive)
                goal = L("守卫旗仍在，返回击败精英|The elite still guards the beacon");
            goalLabel.text = goal;

            bool hasKey = !string.IsNullOrEmpty(Keys[s]);
            if (keyPillRect.gameObject.activeSelf != hasKey)
                keyPillRect.gameObject.SetActive(hasKey);
            if (hasKey)
            {
                keyLabel.text = L(Keys[s]);
                bool hintReady = (s != 22 && idle >= 4f) || (p != null && p.assisted);
                keyLabel.color = hintReady ? ColGold : ColBronzeBright;
            }

            bool helpVisible = s == 22 && idle >= 12f && p != null && !p.assisted;
            if (helpButtonRect.gameObject.activeSelf != helpVisible)
                helpButtonRect.gameObject.SetActive(helpVisible);
            helpButtonLabel.text = L("需要提示？|Need help?");
            float ribbonHeight = helpVisible ? 162f : 124f;
            ribbonRect.sizeDelta = new Vector2(660f, ribbonHeight);
            if (hasKey)
                keyPillRect.anchoredPosition = new Vector2(0f, -84f);
            helpButtonRect.anchoredPosition = new Vector2(0f, -118f);

            hintLabel.text = english ? "[H] Guide  /  [Esc] Menu" : "[H] 指南  /  [Esc] 菜单";

            bool showRefill = s == 19;
            if (refillRoot.gameObject.activeSelf != showRefill)
                refillRoot.gameObject.SetActive(showRefill);
            if (showRefill)
                refillLabel.text = L("训练补给|Refill fervor");
        }

        void EnsureWarningWidgets(int count)
        {
            while (warningWidgets.Count < count)
            {
                var widget = new FerryWarningWidget();
                widget.Root = NewRect("WarningWidget_" + warningWidgets.Count, markerRoot);
                Stretch(widget.Root);

                widget.Bang = NewRect("WarningBang", widget.Root);
                widget.Bang.anchorMin = widget.Bang.anchorMax = Vector2.zero;
                widget.Bang.pivot = new Vector2(0.5f, 0.5f);
                widget.Bang.sizeDelta = new Vector2(46f, 46f);
                AddDoubleBorder(widget.Bang, false);
                var bangTextRt = NewRect("BangText", widget.Bang);
                Stretch(bangTextRt, 4f, 2f, 4f, 2f);
                AddText(bangTextRt, "!", 30, ColGold, TextAnchor.MiddleCenter, false);

                widget.Bar = NewRect("WarningTelegraphBar", widget.Root);
                widget.Bar.anchorMin = widget.Bar.anchorMax = Vector2.zero;
                widget.Bar.pivot = new Vector2(0.5f, 0.5f);
                widget.Bar.sizeDelta = new Vector2(118f, 12f);
                AddImage(widget.Bar, ColObsidianDeep, false);
                var barFillRt = NewRect("BarFill", widget.Bar);
                Stretch(barFillRt, 2f, 2f, 2f, 2f);
                AddImage(barFillRt, ColGold, false);

                widget.Root.gameObject.SetActive(false);
                warningWidgets.Add(widget);
            }
        }

        bool PlaceWorldWidget(RectTransform rt, Vector3 world, Camera cam, float margin = 90f)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool visible = sp.z > 0f && sp.x >= -margin && sp.x <= Screen.width + margin &&
                           sp.y >= -margin && sp.y <= Screen.height + margin;
            if (rt.gameObject.activeSelf != visible)
                rt.gameObject.SetActive(visible);
            if (!visible) return false;
            float scale = overlayCanvas != null ? Mathf.Max(0.0001f, overlayCanvas.scaleFactor) : 1f;
            rt.anchoredPosition = new Vector2(sp.x / scale, sp.y / scale);
            return true;
        }

        void UpdateWorldMarkers(bool visible)
        {
            if (markerRoot == null) return;
            if (markerRoot.gameObject.activeSelf != visible)
                markerRoot.gameObject.SetActive(visible);
            if (!visible) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            FerryTarget focus = null;
            if (targets != null && Step < 22)
            {
                int focusId = Step == 10 ? 9 : Step;
                for (int i = 0; i < targets.Length; i++)
                {
                    var candidate = targets[i];
                    if (candidate != null && candidate.isActiveAndEnabled && candidate.id == focusId)
                    {
                        focus = candidate;
                        break;
                    }
                }
            }

            bool courierFocus = Step <= 4 && messenger != null && messenger.gameObject.activeSelf;
            if (courierFocus)
            {
                if (PlaceWorldWidget(activeMarkerRoot, messenger.position + Vector3.up * 3.05f, cam))
                    activeMarkerText.text = LocalizationService.IsEnglish ? "▼  Courier" : "▼  信使";
            }
            else if (focus != null && focus.IsAlive && !focus.IsCut)
            {
                Bounds b = focus.BodyBounds;
                if (PlaceWorldWidget(activeMarkerRoot, new Vector3(b.center.x, b.max.y + 0.45f, 0f), cam))
                    activeMarkerText.text = focus.Counter
                        ? (LocalizationService.IsEnglish ? "⚔ Counter" : "⚔ 反击")
                        : "▼";
            }
            else if (activeMarkerRoot.gameObject.activeSelf)
            {
                activeMarkerRoot.gameObject.SetActive(false);
            }

            int used = 0;
            if (targets != null)
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    var t = targets[i];
                    if (t == null || !t.isActiveAndEnabled || !t.Warning) continue;
                    EnsureWarningWidgets(used + 1);
                    var widget = warningWidgets[used++];
                    widget.Root.gameObject.SetActive(true);
                    Vector3 bangWorld = t.BodyBounds.center + Vector3.up * (t.BodyBounds.extents.y + 0.65f);
                    PlaceWorldWidget(widget.Bang, bangWorld, cam, 40f);
                    PlaceWorldWidget(widget.Bar, new Vector3(t.Aim, (t.id == 25 ? t.AimY : t.transform.position.y) + 0.12f, 0f), cam, 40f);
                }
            }
            for (int i = used; i < warningWidgets.Count; i++)
            {
                if (warningWidgets[i].Root.gameObject.activeSelf)
                    warningWidgets[i].Root.gameObject.SetActive(false);
            }
        }
    }
}
