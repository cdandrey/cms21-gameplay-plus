using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

#if NET6_0_OR_GREATER
using Il2Cpp;
using Il2CppCMS.Containers;
using Il2CppCMS.UI;
using Il2CppCMS.UI.Description;
using Il2CppCMS.UI.Helpers;
using Il2CppCMS.UI.Logic;
using Il2CppCMS.UI.Logic.Scrap;
using Il2CppCMS.UI.Windows;
using Il2CppInterop.Runtime;
#else
using CMS;
using CMS.Containers;
using CMS.UI;
using CMS.UI.Description;
using CMS.UI.Helpers;
using CMS.UI.Logic;
using CMS.UI.Logic.Scrap;
using CMS.UI.Windows;
using UnhollowerRuntimeLib;
#endif

namespace Cms21GameplayPlus
{
    internal static class PartTuningFeature
    {
        private const float FullCondition = 0.9995f;
        private static int pendingTabRefreshFrame = -1;
        private static int pendingItemsRefreshFrame = -1;
        private static ScrapWindow activeWindow;
        private static GameObject tabRoot;
        private static GameObject tabIcon;
        private static NativeUiFactory.NativeScrapTuningView nativeView;
        private static PartTuningMiniGame tuningMiniGame;
        private static Image[] nativeMinigameBars;
        private static Color[] nativeIdleBarColors;
        private static SelectableIcon[] originalTabIcons;
        private static int originalTabCount;
        private static int originalEnabledTabCount;
        private static Text nativeMoneyText;
        private static int displayedMoney = int.MinValue;
        private static Text nativeMaterialCounterText;
        private static bool nativeCounterSearched;
        private static GameObject tuningModeMarker;
        private static GameObject footerRoot;
        private static NativeUiFactory.FooterHintHandle tuningHint;
        private static NativeUiFactory.FooterHintHandle filterHint;
        private static NativeUiFactory.FooterHintHandle resetFilterHint;
        private static NativeUiFactory.FooterHintHandle closeHint;
        private static Text nativeTextTemplate;
        private static Il2CppSystem.Collections.Generic.List<ChoosePartDownItem> eligibleEntries;
        private static SelectableIcon tuningIcon;
        private static Sprite tabGearSprite;
        private static Vector3 tuningTabIconScale;
        private static bool canTuneSelectedItem;
        private static Button tabButton;
        private static int tuningTabIndex;
        private static InventoryItemDetails tunedPartCard;
        private static RectTransform miniGameCursor;
        private static int lastNativeResultFrame = -1;
        private static Text miniGameStartText;
        private static Image miniGameStartBackground;
        private static Color miniGameStartIdleColor;
        private static int lastMiniGameToggleFrame = -1;
        private static Text miniGameInstructions;
        private static Text materialCostText;
        private static readonly Text[] bonusLabels = new Text[3];
        private static readonly Text[] bonusValues = new Text[3];
        private static bool isTuningMinigameRunning;
        private static float selectedBaseBonus;
        private static Text titleText;
        private static Text lockText;
        private static GameObject lockOverlayRoot;
        private static Text lockedTitleText;
        private struct StockPageMask
        {
            internal CanvasGroup Group;
            internal float Alpha;
            internal bool Interactable;
            internal bool BlocksRaycasts;
            internal bool Created;
        }

        private static readonly List<StockPageMask> stockPageMasks =
            new List<StockPageMask>(4);
        private static readonly List<GameObject> requirementRows =
            new List<GameObject>();
        private static bool isViewLocked;
        private static bool isSkillsLocked;
        private static Text improvementsText;
        private static Text costText;
        private static bool isActive;
        private static Item selectedItem;
        private static string selectedTunedId;
        private static int selectedCost;
        private static int selectedScrapCost;
        private static readonly List<string> tuningVariants = new List<string>();
        private static int tuningVariantIndex;
        private static Button previousVariantButton;
        private static Button nextVariantButton;
        private static GameObject nativeMoneyPanel;
        private static RectTransform nativeStatsContainer;
        private static Vector2 nativeStatsOriginalPosition;
        private static bool isNativeStatsHiddenForLock;
        private static bool nativeStatsWasActiveBeforeLock;
        private static bool isNativePartListHiddenForLock;
        private static bool nativePartListWasActiveBeforeLock;
        private static bool isEscapeClosePending;
        private static int pendingFooterLayoutFrame = -1;

        internal static void OnShow(ScrapWindow window)
        {
            if (window == null || window.topMenu == null ||
                window.topMenu.selectableIcons == null ||
                window.topMenu.selectableIcons.Length < 2 ||
                window.scrapUpgrade == null)
                return;


            if (activeWindow == window && tabIcon != null)
                return;

            OnHide(activeWindow);
            activeWindow = window;
            nativeTextTemplate = window.scrapUpgrade.currentValue != null
                ? window.scrapUpgrade.currentValue
                : window.scrapUpgrade.costTitle;
            originalTabIcons = window.topMenu.selectableIcons;
            originalTabCount = window.topMenu.iconsCount;
            originalEnabledTabCount = window.topMenu.enabledIconsCount;
            tuningTabIndex = originalTabIcons.Length;
            if (tabGearSprite == null)
                tabGearSprite = RepairSkillsFeature.LoadSkillSprite(
                    System.IO.Path.Combine("Mods", "CMS21GameplayPlus",
                        "SkillIndicators", "SI_SkillTuning.png"));
            tuningIcon = NativeUiFactory.CreateNativeTopMenuTab(
                window.topMenu, 1, "CMS21GPPartTuningTab", tabGearSprite);
            if (tuningIcon == null) {
                activeWindow = null;
                originalTabIcons = null;
                return;
            }
            tabIcon = tuningIcon.gameObject;
            Image tuningTabImage = tuningIcon.GetImage();
            if (tuningTabImage != null &&
                tuningTabImage.gameObject != tabIcon) {
                tuningTabImage.rectTransform.localScale *= 0.9f;
                tuningTabIconScale = tuningTabImage.rectTransform.localScale;
            }
            tuningIcon.enabled = true;
            pendingTabRefreshFrame = Time.frameCount + 1;
            tabButton = NativeUiFactory.CreateActionButton(tabIcon.transform,
                "TuningClick", string.Empty, SelectTuningTab);
            NativeUiFactory.Stretch(tabButton.GetComponent<RectTransform>(),
                0f, 0f, 0f, 0f);
            Image buttonImage = tabButton.GetComponent<Image>();
            if (buttonImage != null)
                buttonImage.color = Color.clear;
            ColorBlock buttonColors = tabButton.colors;
            buttonColors.normalColor = Color.clear;
            buttonColors.highlightedColor = Color.clear;
            buttonColors.pressedColor = Color.clear;
            buttonColors.selectedColor = Color.clear;
            tabButton.colors = buttonColors;
            Navigation tabNavigation = tabButton.navigation;
            tabNavigation.mode = Navigation.Mode.None;
            tabButton.navigation = tabNavigation;

            tuningModeMarker = NativeUiFactory.CreateUiObject(
                "CMS21GPPartTuningActive", window.transform);
            tuningModeMarker.SetActive(false);
            footerRoot = NativeUiFactory.CreateUiObject(
                "CMS21GPPartTuningFooter", window.transform);
            LayoutElement footerLayout = footerRoot.AddComponent<LayoutElement>();
            footerLayout.ignoreLayout = true;
            RectTransform nativeFooter = window.scrapProduction != null &&
                window.scrapProduction.uiDescription != null
                ? window.scrapProduction.uiDescription.GetComponent<RectTransform>()
                : null;
            if (nativeFooter == null && window.uiDescription != null)
                nativeFooter = window.uiDescription.GetComponent<RectTransform>();
            RectTransform footerRect = footerRoot.GetComponent<RectTransform>();
            Bounds nativeBounds;
            if (nativeFooter != null &&
                NativeUiFactory.TryGetRectTransformBounds(nativeFooter,
                    footerRect.parent, out nativeBounds)) {
                footerRect.anchorMin = new Vector2(0.5f, 0.5f);
                footerRect.anchorMax = footerRect.anchorMin;
                footerRect.pivot = new Vector2(0.5f, 0.5f);
                footerRect.sizeDelta = new Vector2(
                    nativeBounds.size.x, nativeBounds.size.y);
                footerRect.localPosition = nativeBounds.center;
            }
            ControlDescription source = FindNativeHintSource(window);
            ControlDescription holdSource = FindHoldHintSource(window);
            ControlDescription closeSource = FindCloseHintSource(window);
            if (source == null)
                source = closeSource != null ? closeSource : holdSource;
            string closeLabel = closeSource != null &&
                closeSource.texts != null && closeSource.texts.Length > 0 &&
                closeSource.texts[0] != null
                    ? closeSource.texts[0].text
                    : ModLocalization.Get("LOC_PartTuningClose");
            if (source != null) {
                NativeUiFactory.ControlHintRowHandle hints =
                    NativeUiFactory.CreateControlHintRow(
                        new NativeUiFactory.ControlHintRowOptions {
                            Parent = footerRoot.transform,
                            Source = source,
                            Name = "CMS21GPPartTuningHints",
                            Spacing = 16f,
                            NormalizeItems = true,
                            LayoutItems = true,
                            Hints = new NativeUiFactory.ControlHintSpec[] {
                                new NativeUiFactory.ControlHintSpec {
                                    Name = "CMS21GP_Tune",
                                    Source = holdSource != null
                                        ? holdSource : source,
                                    Template = holdSource != null
                                        ? holdSource : source,
                                    Keys = new string[] { "Space" },
                                    Label = ModLocalization.Get(
                                        "LOC_PartTuningHint"),
                                    CanHold = false,
                                },
                                new NativeUiFactory.ControlHintSpec {
                                    Name = "CMS21GP_Close",
                                    Source = closeSource != null
                                        ? closeSource : source,
                                    Keys = new string[] { "Esc" },
                                    Label = closeLabel,
                                },
                                new NativeUiFactory.ControlHintSpec {
                                    Name = "CMS21GP_Filter",
                                    Keys = new string[] { "MouseLeft" },
                                    Label = ModLocalization.Get(
                                        "LOC_PartTuningSetFilter"),
                                },
                                new NativeUiFactory.ControlHintSpec {
                                    Name = "CMS21GP_ClearFilters",
                                    Keys = new string[] { "LeftAlt" },
                                    Label = ModLocalization.Get(
                                        "LOC_PartTuningResetFilters"),
                                },
                            },
                        });
                if (hints != null && hints.Hints.Count == 4) {
                    tuningHint = hints.Hints[0];
                    closeHint = hints.Hints[1];
                    filterHint = hints.Hints[2];
                    resetFilterHint = hints.Hints[3];
                }
            }
            if (footerRoot != null)
                footerRoot.SetActive(false);
            SetNativeHintsActive(false);
            CreateNativeTuningView(window);
            SetTuningViewVisible(false);
        }

        internal static void OnHide(ScrapWindow window)
        {
            if (window != activeWindow)
                return;
            if (isActive)
                Input.ResetInputAxes();
            SetLockedView(false);
            StopTuningAnimation();
            RestoreStockPages();
            isTuningMinigameRunning = false;
            RestoreIdleBars();
            isEscapeClosePending = false;
            RestoreNativeScrapCounter();
            isActive = false;
            selectedItem = null;
            selectedTunedId = null;
            if (tabRoot != null)
                UnityEngine.Object.Destroy(tabRoot);
            if (lockOverlayRoot != null)
                UnityEngine.Object.Destroy(lockOverlayRoot);
            requirementRows.Clear();
            if (tuningModeMarker != null)
                UnityEngine.Object.Destroy(tuningModeMarker);
            if (footerRoot != null)
                UnityEngine.Object.Destroy(footerRoot);
            if (tuningHint != null)
                NativeUiFactory.DestroyFooterHint(tuningHint);
            if (filterHint != null)
                NativeUiFactory.DestroyFooterHint(filterHint);
            if (resetFilterHint != null)
                NativeUiFactory.DestroyFooterHint(resetFilterHint);
            if (closeHint != null)
                NativeUiFactory.DestroyFooterHint(closeHint);
            if (tabIcon != null && window != null && window.topMenu != null) {
                NativeUiFactory.RestoreNativeTopMenuTabs(window.topMenu,
                    originalTabIcons, originalTabCount,
                    originalEnabledTabCount);
                UnityEngine.Object.Destroy(tabIcon);
            }
            activeWindow = null;
            pendingTabRefreshFrame = -1;
            pendingItemsRefreshFrame = -1;
            pendingFooterLayoutFrame = -1;
            tabRoot = null;
            nativeView = null;
            tuningMiniGame = null;
            lastNativeResultFrame = -1;
            nativeMinigameBars = null;
            nativeIdleBarColors = null;
            tabIcon = null;
            originalTabIcons = null;
            tuningModeMarker = null;
            footerRoot = null;
            tuningHint = null;
            filterHint = null;
            resetFilterHint = null;
            closeHint = null;
            nativeTextTemplate = null;
            eligibleEntries = null;
            tuningIcon = null;
            canTuneSelectedItem = false;
            tabButton = null;
            tunedPartCard = null;
            miniGameCursor = null;
            miniGameStartText = null;
            miniGameStartBackground = null;
            lastMiniGameToggleFrame = -1;
            miniGameInstructions = null;
            materialCostText = null;
            isTuningMinigameRunning = false;
            for (int index = 0; index < bonusLabels.Length; index++) {
                bonusLabels[index] = null;
                bonusValues[index] = null;
            }
            previousVariantButton = null;
            nextVariantButton = null;
            tuningVariants.Clear();
            tuningVariantIndex = 0;
            titleText = null;
            lockText = null;
            lockOverlayRoot = null;
            lockedTitleText = null;
            isViewLocked = false;
            isSkillsLocked = false;
            isNativePartListHiddenForLock = false;
            improvementsText = null;
            costText = null;
        }

        internal static void OnNativeTabSelected(ScrapWindow window)
        {
            if (window == activeWindow)
                pendingTabRefreshFrame = Time.frameCount + 1;
            if (window != activeWindow || !isActive)
                return;
            pendingItemsRefreshFrame = -1;
            SetLockedView(false);
            StopTuningAnimation();
            RestoreStockPages();
            if (lockText != null)
                lockText.gameObject.SetActive(false);
            isActive = false;
            isTuningMinigameRunning = false;
            RestoreIdleBars();
            isEscapeClosePending = false;
            selectedItem = null;
            RestoreNativeScrapCounter();
            SetTuningViewVisible(false);
            if (tabRoot != null)
                tabRoot.SetActive(false);
            if (lockOverlayRoot != null)
                lockOverlayRoot.SetActive(false);
            if (footerRoot != null)
                footerRoot.SetActive(false);
            if (tuningModeMarker != null)
                tuningModeMarker.SetActive(false);
            SetNativeHintsActive(false);
            if (activeWindow.uiDescription != null)
                activeWindow.uiDescription.Show();
            if (activeWindow.scrapProduction != null &&
                activeWindow.scrapProduction.IsActive &&
                activeWindow.scrapProduction.uiDescription != null)
                activeWindow.scrapProduction.uiDescription.Show();
            if (activeWindow.scrapUpgrade != null &&
                activeWindow.scrapUpgrade.IsActive &&
                activeWindow.scrapUpgrade.uiDescription != null)
                activeWindow.scrapUpgrade.uiDescription.Show();
        }

        private static void SelectTuningTab()
        {
            if (activeWindow != null && activeWindow.topMenu != null &&
                activeWindow.topMenu.currentSelected != tuningTabIndex)
                activeWindow.topMenu.OnIconClick(tuningTabIndex);
        }

        internal static bool OnTabChanged(ScrapWindow window, int tabIndex)
        {
            if (window != activeWindow || tabIndex != tuningTabIndex) {
                if (window == activeWindow) {
                    if (isActive) {
                        StopTuningAnimation();
                    }
                    RestoreStockPages();
                    pendingItemsRefreshFrame = -1;
                    pendingTabRefreshFrame = Time.frameCount + 1;
                }
                return true;
            }
            if (!isActive) {
                pendingTabRefreshFrame = Time.frameCount + 1;
                Activate();
            }
            return false;
        }

        private static ControlDescription FindNativeHintSource(ScrapWindow window)
        {
            UIDescription description = window.scrapProduction.uiDescription;
            if (description == null || description.descriptions == null ||
                description.descriptions.Length == 0)
                description = window.uiDescription;
            if (description == null || description.descriptions == null)
                return null;
            for (int index = 0; index < description.descriptions.Length;
                    index++) {
                ControlDescription hint = description.descriptions[index];
                if (hint != null && hint.gameObject != null)
                    return hint;
            }
            return null;
        }

        private static ControlDescription FindCloseHintSource(ScrapWindow window)
        {
            UIDescription description = window != null ? window.uiDescription : null;
            if (description == null || description.descriptions == null)
                return null;
            foreach (ControlDescription hint in description.descriptions) {
                if (hint == null || hint.texts == null ||
                    hint.texts.Length == 0 || hint.texts[0] == null)
                    continue;
                string label = hint.texts[0].text ?? string.Empty;
                if (label.IndexOf("ЗАКР", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    label.IndexOf("CLOSE", StringComparison.OrdinalIgnoreCase) >= 0)
                    return hint;
            }
            return null;
        }

        private static void UseNativeMoneyCounter()
        {
            if (nativeCounterSearched)
                return;
            nativeCounterSearched = true;

            UnhollowerBaseLib.Il2CppReferenceArray<UnityEngine.Object> texts =
                Resources.FindObjectsOfTypeAll(
                    UnhollowerRuntimeLib.Il2CppType.Of<Text>());
            foreach (UnityEngine.Object obj in texts) {
                Text candidate = obj != null ? obj.TryCast<Text>() : null;
                if (candidate == null ||
                    !candidate.gameObject.activeInHierarchy ||
                    candidate.name != "Current")
                    continue;
                Transform scrap = candidate.transform.parent;
                if (scrap == null || scrap.name != "Scrap" ||
                    scrap.parent == null || scrap.parent.name != "StatsContainer")
                    continue;

                nativeMoneyPanel = GameObject.Instantiate(
                    scrap.gameObject, scrap.parent);
                nativeMoneyPanel.name = "CMS21GPPartTuningMoney";
                nativeMoneyPanel.transform.SetSiblingIndex(
                    scrap.GetSiblingIndex() + 1);
                Transform amount = nativeMoneyPanel.transform.Find("Current");
                Transform symbol = nativeMoneyPanel.transform.Find("Image");
                nativeMoneyText = amount != null ? amount.GetComponent<Text>() : null;
                Text moneySymbol = symbol != null
                    ? symbol.GetComponent<Text>() : null;
                if (nativeMoneyText == null || moneySymbol == null) {
                    UnityEngine.Object.Destroy(nativeMoneyPanel);
                    nativeMoneyPanel = null;
                    nativeMoneyText = null;
                    return;
                }
                nativeMaterialCounterText = candidate;
                nativeMoneyText.color = new Color(1f, 0.9f, 0.08f, 1f);
                nativeMoneyText.font = candidate.font;
                nativeMoneyText.fontSize = candidate.fontSize;
                nativeMoneyText.alignment = candidate.alignment;
                nativeMoneyText.lineSpacing = candidate.lineSpacing;
                nativeMoneyText.horizontalOverflow = HorizontalWrapMode.Overflow;
                RectTransform moneyValueRect = nativeMoneyText.rectTransform;
                RectTransform scrapValueRect = candidate.rectTransform;
                moneyValueRect.anchorMin = new Vector2(
                    moneyValueRect.anchorMin.x, scrapValueRect.anchorMin.y);
                moneyValueRect.anchorMax = new Vector2(
                    moneyValueRect.anchorMax.x, scrapValueRect.anchorMax.y);
                moneyValueRect.pivot = new Vector2(
                    moneyValueRect.pivot.x, scrapValueRect.pivot.y);
                moneyValueRect.anchoredPosition = new Vector2(
                    moneyValueRect.anchoredPosition.x,
                    scrapValueRect.anchoredPosition.y);
                moneySymbol.gameObject.SetActive(false);
                nativeMoneyText.text = "CR " + GlobalData.PlayerMoney.ToString("N0");
                LayoutElement amountLayout =
                    nativeMoneyText.GetComponent<LayoutElement>();
                if (amountLayout != null)
                    amountLayout.preferredWidth = nativeMoneyText.preferredWidth;
                RectTransform stats = scrap.parent.GetComponent<RectTransform>();
                if (stats != null) {
                    nativeStatsContainer = stats;
                    nativeStatsOriginalPosition = stats.anchoredPosition;
                    stats.anchoredPosition += new Vector2(0f,
                        candidate.rectTransform.rect.height - 10f);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(stats);
                }
                break;
            }
        }

        private static void RestoreNativeScrapCounter()
        {
            if (isNativeStatsHiddenForLock && nativeStatsContainer != null)
                nativeStatsContainer.gameObject.SetActive(nativeStatsWasActiveBeforeLock);
            isNativeStatsHiddenForLock = false;
            if (nativeStatsContainer != null)
                nativeStatsContainer.anchoredPosition = nativeStatsOriginalPosition;
            if (nativeMoneyPanel != null)
                UnityEngine.Object.Destroy(nativeMoneyPanel);
            nativeStatsContainer = null;
            nativeMoneyPanel = null;
            nativeMoneyText = null;
            nativeMaterialCounterText = null;
            displayedMoney = int.MinValue;
            nativeCounterSearched = false;
        }

        private static ControlDescription FindHoldHintSource(ScrapWindow window)
        {
            UIDescription description = window.scrapProduction != null
                ? window.scrapProduction.uiDescription : null;
            if (description == null || description.descriptions == null)
                return null;
            foreach (ControlDescription hint in description.descriptions) {
                if (hint != null && hint.canHold)
                    return hint;
            }
            return null;
        }

        private static void SetNativeHintsActive(bool active)
        {
            NativeUiFactory.SetFooterHintActive(tuningHint, active);
            NativeUiFactory.SetFooterHintActive(filterHint, active);
            NativeUiFactory.SetFooterHintActive(resetFilterHint, active);
            NativeUiFactory.SetFooterHintPassive(tuningHint);
            NativeUiFactory.SetFooterHintPassive(filterHint);
            NativeUiFactory.SetFooterHintPassive(resetFilterHint);
            NativeUiFactory.SetFooterHintActive(closeHint, isActive);
            NativeUiFactory.SetFooterHintPassive(closeHint);
        }

        private static void Activate()
        {
            ScrapWindow window = activeWindow;
            if (window == null)
                return;

            if (tabRoot == null)
                CreateNativeTuningView(window);
            if (tabRoot == null) {
                return;
            }
            HideStockPages();
            isActive = true;
            isTuningMinigameRunning = false;
            RefreshMinigameLabel();
            if (tuningModeMarker != null)
                tuningModeMarker.SetActive(true);
            SetTuningViewVisible(true);
            tabRoot.SetActive(true);
            RectTransform pageRect = tabRoot.GetComponent<RectTransform>();
            if (pageRect != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(pageRect);
            PositionNativeVariantButtons();
            UseNativeMoneyCounter();
            if (footerRoot != null)
                footerRoot.SetActive(true);
            SetNativeHintsActive(true);
            PositionNativeFooter();
            HideNativeDescriptions();
            RefreshBalance();
            RefreshItems();
            HideNativeDescriptions();
            RestoreIdleBars();
            if (miniGameStartText != null)
                miniGameStartText.text = ModLocalization.Get("LOC_PartTuningStart");
            RefreshMinigameLabel();
            PositionNativeFooter();
            pendingFooterLayoutFrame = Time.frameCount + 3;
        }

        private static void StopTuningAnimation()
        {
            if (tuningMiniGame != null)
                tuningMiniGame.Cancel();
            isTuningMinigameRunning = false;
            RestoreIdleBars();
            RefreshMinigameLabel();
        }

        private static void ActivateMiniGameView()
        {
            if (tabRoot == null || tuningMiniGame == null)
                return;
            BindTuningStartButton();
            HideNativeDescriptions();
        }

        private static void HideStockPages()
        {
            if (activeWindow == null)
                return;
            ScrapProduction source = activeWindow.scrapProduction;
            if (source != null && source.IsActive)
                source.Hide();
            if (activeWindow.scrapUpgrade != null &&
                activeWindow.scrapUpgrade.IsActive)
                activeWindow.scrapUpgrade.Hide();

            MaskStockPage(source != null ? source.gameObject : null);
            MaskStockPage(activeWindow.scrapUpgrade != null
                ? activeWindow.scrapUpgrade.gameObject : null);
            Transform noItems = activeWindow.transform.Find("ScrapProductionNoItems");
            Transform upgradeNoItems = activeWindow.transform.Find("ScrapUpgradeNoItems");
            MaskStockPage(noItems != null ? noItems.gameObject : null);
            MaskStockPage(upgradeNoItems != null ? upgradeNoItems.gameObject : null);
        }

        private static void MaskStockPage(GameObject page)
        {
            if (page == null)
                return;
            CanvasGroup group = page.GetComponent<CanvasGroup>();
            bool created = group == null;
            if (created)
                group = page.AddComponent<CanvasGroup>();
            stockPageMasks.Add(new StockPageMask {
                Group = group,
                Alpha = group.alpha,
                Interactable = group.interactable,
                BlocksRaycasts = group.blocksRaycasts,
                Created = created,
            });
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        private static void RestoreStockPages()
        {
            foreach (StockPageMask mask in stockPageMasks) {
                if (mask.Group == null)
                    continue;
                mask.Group.alpha = mask.Alpha;
                mask.Group.interactable = mask.Interactable;
                mask.Group.blocksRaycasts = mask.BlocksRaycasts;
                if (mask.Created)
                    UnityEngine.Object.Destroy(mask.Group);
            }
            stockPageMasks.Clear();
        }

        private static void RestoreIdleBars()
        {
            if (nativeMinigameBars == null || nativeIdleBarColors == null)
                return;
            for (int index = 0; index < nativeMinigameBars.Length &&
                    index < nativeIdleBarColors.Length; index++) {
                if (nativeMinigameBars[index] != null) {
                    nativeMinigameBars[index].color = nativeIdleBarColors[index];
                    nativeMinigameBars[index].canvasRenderer.SetColor(Color.white);
                }
            }
        }

        private static void SetTuningViewVisible(bool visible)
        {
            if (tabRoot == null)
                return;
            CanvasGroup group = tabRoot.GetComponent<CanvasGroup>();
            if (group == null)
                group = tabRoot.AddComponent<CanvasGroup>();
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = visible;
            group.interactable = visible;
            if (!visible && lockText != null)
                lockText.gameObject.SetActive(false);
        }

        private static void HideNativeDescriptions()
        {
            if (activeWindow == null)
                return;
            if (activeWindow.uiDescription != null)
                activeWindow.uiDescription.Hide();
            if (activeWindow.scrapProduction != null &&
                activeWindow.scrapProduction.uiDescription != null)
                activeWindow.scrapProduction.uiDescription.Hide();
            if (activeWindow.scrapUpgrade != null &&
                activeWindow.scrapUpgrade.uiDescription != null)
                activeWindow.scrapUpgrade.uiDescription.Hide();
        }

        private static void CreateNativeTuningView(ScrapWindow window)
        {
            nativeView = NativeUiFactory.CloneNativeTuningView(window);
            if (nativeView == null || nativeView.Root == null)
                return;
            tabRoot = nativeView.Root;
            tunedPartCard = nativeView.Card;
            miniGameCursor = nativeView.Cursor;
            tuningMiniGame = new PartTuningMiniGame(miniGameCursor,
                nativeView.Bars);
            miniGameStartBackground = nativeView.StartBackground;
            miniGameStartIdleColor = miniGameStartBackground != null
                ? miniGameStartBackground.color : Color.white;
            miniGameStartText = nativeView.StartText;
            BindTuningStartButton();
            miniGameInstructions = nativeView.Instructions;
            nativeMinigameBars = nativeView.Bars;
            if (nativeMinigameBars != null) {
                nativeIdleBarColors = new Color[nativeMinigameBars.Length];
                for (int index = 0; index < nativeMinigameBars.Length; index++) {
                    Image bar = nativeMinigameBars[index];
                    if (bar == null)
                        continue;
                    nativeIdleBarColors[index] = bar.color;
                    bar.gameObject.SetActive(true);
                }
            }
            titleText = nativeView.Title;
            improvementsText = nativeView.ResultsTitle;
            Text lockTemplate = miniGameInstructions != null
                ? miniGameInstructions : nativeTextTemplate;
            RectTransform canvasRect = GetTuningCanvasRect(window);
            lockOverlayRoot = NativeUiFactory.CreateUiObject(
                "CMS21GPPartTuningLockOverlay",
                canvasRect != null ? canvasRect : window.transform);
            RectTransform overlayRect =
                lockOverlayRoot.GetComponent<RectTransform>();
            NativeUiFactory.Stretch(overlayRect, 0f, 0f, 0f, 0f);
            lockOverlayRoot.transform.SetAsLastSibling();
            if (titleText != null) {
                lockedTitleText = NativeUiFactory.CloneNativeText(titleText,
                    lockOverlayRoot.transform, "LockedTuningTitle",
                    ModLocalization.Get("LOC_PartTuningTitle"),
                    titleText.fontSize, titleText.alignment, titleText.color);
                PositionLockedTitle();
                DisableTuningTextOutline(lockedTitleText);
            }
            if (lockTemplate != null) {
                lockText = NativeUiFactory.CloneNativeText(lockTemplate,
                    lockOverlayRoot.transform, "TuningRequirements", "",
                    Mathf.Max(11, lockTemplate.fontSize * 2 - 10),
                    TextAnchor.MiddleCenter, Color.white);
                if (lockText != null) {
                    DisableTuningTextOutline(lockText);
                    RectTransform lockRect = lockText.rectTransform;
                    lockRect.anchorMin = new Vector2(0.5f, 0.5f);
                    lockRect.anchorMax = lockRect.anchorMin;
                    lockRect.pivot = new Vector2(0.5f, 0.5f);
                    lockText.horizontalOverflow = HorizontalWrapMode.Wrap;
                    lockText.verticalOverflow = VerticalWrapMode.Overflow;
                    lockText.resizeTextForBestFit = false;
                    LayoutElement lockLayout = lockText.GetComponent<LayoutElement>();
                    if (lockLayout == null)
                        lockLayout = lockText.gameObject.AddComponent<LayoutElement>();
                    lockLayout.ignoreLayout = true;
                    lockText.gameObject.SetActive(false);
                }
            }
            lockOverlayRoot.SetActive(false);
            for (int index = 0; index < bonusLabels.Length; index++) {
                bonusLabels[index] = nativeView.ResultLabels[index];
                bonusValues[index] = nativeView.ResultValues[index];
            }

            if (titleText != null) {
                titleText.text = ModLocalization.Get("LOC_PartTuningTitle");
                titleText.gameObject.SetActive(true);
            }
            if (miniGameInstructions != null)
                miniGameInstructions.text =
                    "Целься в синию и зелёные зоны, чтобы получить дополнительные бонусы тюнинга";
            if (improvementsText != null) {
                improvementsText.text = ModLocalization.Get("LOC_PartTuningBonuses");
                improvementsText.color = Color.red;
                improvementsText.fontSize = Mathf.Max(1,
                    improvementsText.fontSize - 1);
            }
            for (int index = 0; index < bonusLabels.Length; index++) {
                if (bonusLabels[index] != null) {
                    bonusLabels[index].text = index == 0
                        ? ModLocalization.Get("LOC_PartTuningNormal")
                        : index == 1
                            ? ModLocalization.Get("LOC_PartTuningQualityGrade")
                            : ModLocalization.Get("LOC_PartTuningPerfect");
                    bonusLabels[index].fontSize = Mathf.Max(1,
                        bonusLabels[index].fontSize - 4);
                }
                if (bonusValues[index] != null) {
                    bonusValues[index].color = Color.red;
                    bonusValues[index].fontSize = Mathf.Max(1,
                        bonusValues[index].fontSize - 3);
                }
            }
            if (miniGameStartText != null) {
                miniGameStartText.text = ModLocalization.Get("LOC_PartTuningStart");
                miniGameStartText.color = Color.white;
            }
            if (nativeView.ResultLabels[0] != null) {
                float minX = nativeView.ResultLabels[0].transform.position.x;
                foreach (Text text in tabRoot.GetComponentsInChildren<Text>(true)) {
                    if (text.text != null && text.text.Trim() == "¾" &&
                        text.transform.position.x > minX)
                        text.gameObject.SetActive(false);
                }
                foreach (Image image in tabRoot.GetComponentsInChildren<Image>(true)) {
                    if (image.sprite == null ||
                        image.transform.position.x <= minX)
                        continue;
                    string sprite = image.sprite.name ?? string.Empty;
                    if (sprite.IndexOf("scrap", StringComparison.OrdinalIgnoreCase) >= 0)
                        image.gameObject.SetActive(false);
                }
            }

            RestoreIdleBars();
            CreateNativeTuningCost(window);

            previousVariantButton = CreateVariantButton(
                "PreviousTuningVariant", new Vector2(0f, 0f), true, -1);
            nextVariantButton = CreateVariantButton(
                "NextTuningVariant", new Vector2(0f, 0f), false, 1);
            PositionNativeVariantButtons();
            if (previousVariantButton != null)
                previousVariantButton.gameObject.SetActive(false);
            if (nextVariantButton != null)
                nextVariantButton.gameObject.SetActive(false);
        }

        private static void BindTuningStartButton()
        {
            if (miniGameStartBackground == null || tabRoot == null)
                return;
            Button button = miniGameStartBackground.GetComponent<Button>();
            if (button == null)
                return;
            UnityEventUtility.RemoveAllListeners(button);
            button.onClick.AddListener(
                DelegateSupport.ConvertDelegate<UnityAction>(
                    new Action(OnMiniGameButtonClicked)));
            button.enabled = true;
            button.interactable = true;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            miniGameStartBackground.raycastTarget = true;
            for (Transform parent = button.transform.parent;
                    parent != null && parent != tabRoot.transform;
                    parent = parent.parent) {
                CanvasGroup group = parent.GetComponent<CanvasGroup>();
                if (group != null) {
                    group.blocksRaycasts = true;
                    group.interactable = true;
                }
            }
        }

        private static void CreateNativeTuningCost(ScrapWindow window)
        {
            Text template = miniGameInstructions != null
                ? miniGameInstructions : nativeTextTemplate;
            if (template == null)
                return;
            Transform parent = template.transform.parent;
            costText = NativeUiFactory.CloneNativeText(template, parent,
                "TuningCreditCost", "", template.fontSize,
                TextAnchor.MiddleLeft, new Color(1f, 0.9f, 0.08f, 1f));
            materialCostText = NativeUiFactory.CloneNativeText(template, parent,
                "TuningMaterialCost", "", template.fontSize,
                TextAnchor.MiddleLeft, template.color);
            if (costText == null || materialCostText == null)
                return;
            RectTransform aim = template.rectTransform;
            NativeUiFactory.CopyRect(aim, costText.rectTransform);
            NativeUiFactory.CopyRect(aim, materialCostText.rectTransform);
            Text[] costLabels = { costText, materialCostText };
            foreach (Text label in costLabels) {
                LayoutElement layout = label.GetComponent<LayoutElement>();
                if (layout == null)
                    layout = label.gameObject.AddComponent<LayoutElement>();
                layout.ignoreLayout = true;
            }
            costText.rectTransform.anchoredPosition += new Vector2(0f, 98f);
            materialCostText.rectTransform.anchoredPosition += new Vector2(0f, 68f);
            costText.gameObject.SetActive(true);
            materialCostText.gameObject.SetActive(true);
        }

        private static void RefreshBalance()
        {
            if (nativeMoneyText == null)
                UseNativeMoneyCounter();
            if (nativeMoneyText == null)
                return;
            displayedMoney = GlobalData.PlayerMoney;
            nativeMoneyText.text = "CR " + displayedMoney.ToString("N0");
        }

        internal static bool HandleInputPrefix(ScrapWindow window)
        {
            if (window != activeWindow || !isActive)
                return true;
            if (Input.GetKeyDown(KeyCode.Escape)) {
                if (isTuningMinigameRunning)
                    StopTuningAnimation();
                isEscapeClosePending = true;
            }
            if (isEscapeClosePending)
                return false;
            if (Input.GetKeyDown(KeyCode.Space)) {
                if (Time.frameCount == lastNativeResultFrame)
                    return false;
                ToggleTuningMinigame();
                return false;
            }
            if (Input.GetKey(KeyCode.Space) || Input.GetKeyUp(KeyCode.Space) ||
                Input.GetKey(KeyCode.Escape) || Input.GetKeyUp(KeyCode.Escape))
                return false;
            return !isTuningMinigameRunning;
        }

        internal static void TickInput(ScrapWindow window)
        {
            if (window == activeWindow && pendingTabRefreshFrame >= 0 &&
                Time.frameCount >= pendingTabRefreshFrame) {
                pendingTabRefreshFrame = -1;
                TopMenu menu = window.topMenu;
                if (menu != null && menu.selectableIcons != null &&
                    menu.selectableIcons.Length > tuningTabIndex) {
                    Transform iconsParent =
                        menu.selectableIcons[0].transform.parent;
                    RectTransform layout = iconsParent != null
                        ? iconsParent.GetComponent<RectTransform>() : null;
                    if (layout != null)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(layout);
                    menu.RefreshSelection();
                    if (tuningIcon != null) {
                        Image iconImage = tuningIcon.GetImage();
                        if (iconImage != null && iconImage.gameObject != tabIcon)
                            iconImage.rectTransform.localScale = tuningTabIconScale;
                    }
                }
            }
            if (!isActive || window != activeWindow)
                return;
            if (pendingItemsRefreshFrame >= 0 &&
                Time.frameCount >= pendingItemsRefreshFrame) {
                pendingItemsRefreshFrame = -1;
                RefreshItems();
                HideNativeDescriptions();
                return;
            }
            if (isEscapeClosePending) {
                if (!Input.GetKey(KeyCode.Escape)) {
                    window.Hide(false);
                }
                return;
            }
            if (pendingFooterLayoutFrame >= 0 &&
                Time.frameCount >= pendingFooterLayoutFrame) {
                pendingFooterLayoutFrame = -1;
                PositionNativeFooter();
            }

            if (nativeMoneyText != null &&
                GlobalData.PlayerMoney != displayedMoney)
                RefreshBalance();
            if (isViewLocked)
                return;
            if (isTuningMinigameRunning && tuningMiniGame != null)
                tuningMiniGame.Update();
        }

        private static void SetLockedView(bool locked)
        {
            if (locked && !isViewLocked)
                StopTuningAnimation();
            isViewLocked = locked;
            if (tabRoot != null)
                tabRoot.SetActive(isActive && !locked);
            if (lockOverlayRoot != null) {
                lockOverlayRoot.SetActive(isActive && locked);
                if (locked)
                    lockOverlayRoot.transform.SetAsLastSibling();
            }
            GameObject partList = activeWindow != null &&
                activeWindow.choosePartDownWindow != null
                    ? activeWindow.choosePartDownWindow.gameObject : null;
            if (locked && partList != null) {
                if (!isNativePartListHiddenForLock) {
                    nativePartListWasActiveBeforeLock = partList.activeSelf;
                    isNativePartListHiddenForLock = true;
                }
                partList.SetActive(false);
            } else if (!locked && isNativePartListHiddenForLock) {
                if (partList != null)
                    partList.SetActive(nativePartListWasActiveBeforeLock);
                isNativePartListHiddenForLock = false;
            }
            if (locked && !isNativeStatsHiddenForLock &&
                nativeStatsContainer != null) {
                nativeStatsWasActiveBeforeLock =
                    nativeStatsContainer.gameObject.activeSelf;
                nativeStatsContainer.gameObject.SetActive(false);
                isNativeStatsHiddenForLock = true;
            } else if (!locked && isNativeStatsHiddenForLock) {
                if (nativeStatsContainer != null)
                    nativeStatsContainer.gameObject.SetActive(
                        nativeStatsWasActiveBeforeLock);
                isNativeStatsHiddenForLock = false;
            }
            if (footerRoot != null)
                footerRoot.SetActive(isActive);
            SetNativeHintsActive(isActive && !locked);
        }

        private static RectTransform GetTuningCanvasRect(ScrapWindow window)
        {
            if (window == null)
                return null;
            Canvas canvas = window.GetComponentInParent(
                Il2CppType.Of<Canvas>(), true) as Canvas;
            return canvas != null && canvas.rootCanvas != null
                ? canvas.rootCanvas.GetComponent<RectTransform>() : null;
        }

        private static void PositionLockedTitle()
        {
            if (lockedTitleText == null || titleText == null ||
                lockOverlayRoot == null)
                return;
            RectTransform target = lockedTitleText.rectTransform;
            RectTransform sourceTitle = titleText.rectTransform;
            if (activeWindow != null) {
                Transform noItemsTitle = activeWindow.transform.Find(
                    "ScrapProductionNoItems/MainLabel");
                if (noItemsTitle != null && noItemsTitle.gameObject.activeInHierarchy) {
                    RectTransform nativeTitle =
                        noItemsTitle.GetComponent<RectTransform>();
                    if (nativeTitle != null)
                        sourceTitle = nativeTitle;
                }
            }
            Bounds bounds;
            if (!NativeUiFactory.TryGetRectTransformBounds(
                    sourceTitle, lockOverlayRoot.transform,
                    out bounds))
                return;
            target.anchorMin = new Vector2(0.5f, 0.5f);
            target.anchorMax = target.anchorMin;
            target.pivot = new Vector2(0.5f, 0.5f);
            target.sizeDelta = new Vector2(Mathf.Max(bounds.size.x, 420f),
                bounds.size.y);
            target.localPosition = bounds.center;
            target.localScale = Vector3.one;
            lockedTitleText.resizeTextForBestFit = false;
            lockedTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private static void PositionLockText()
        {
            if (lockText == null || lockOverlayRoot == null)
                return;
            RectTransform container =
                lockOverlayRoot.GetComponent<RectTransform>();
            RectTransform rect = lockText.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(container.rect.width * 0.8f,
                lockText.fontSize * 2.5f);
            rect.anchoredPosition = isSkillsLocked
                ? new Vector2(0f, 30f) : Vector2.zero;
            rect.localScale = Vector3.one;
            lockText.alignment = TextAnchor.MiddleCenter;
            lockText.horizontalOverflow = HorizontalWrapMode.Overflow;
            lockText.verticalOverflow = VerticalWrapMode.Overflow;
            lockText.enabled = true;
            lockText.resizeTextForBestFit = false;
        }

        private static void DisableTuningTextOutline(Text text)
        {
            if (text == null)
                return;
            foreach (Shadow effect in text.GetComponents<Shadow>()) {
                if (effect != null)
                    effect.enabled = false;
            }
            text.color = Color.white;
            if (text.canvasRenderer != null)
                text.canvasRenderer.SetColor(Color.white);
        }

        private static void ShowRequirements(string requirements)
        {
            foreach (GameObject row in requirementRows) {
                if (row != null)
                    UnityEngine.Object.Destroy(row);
            }
            requirementRows.Clear();
            if (lockOverlayRoot == null || lockText == null ||
                string.IsNullOrWhiteSpace(requirements))
                return;

            string[] names = requirements.Trim().Replace("\r", "")
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            float fontSize = lockText.fontSize;
            float iconSize = fontSize * 1.35f;
            float iconGap = fontSize * 0.35f;
            float itemGap = fontSize * 1.15f;
            float rowHeight = fontSize * 2.1f;
            for (int start = 0, rowIndex = 0; start < names.Length;
                    start += 4, rowIndex++) {
                int count = Math.Min(4, names.Length - start);
                GameObject row = NativeUiFactory.CreateUiObject(
                    "TuningRequirementsRow" + rowIndex,
                    lockOverlayRoot.transform);
                requirementRows.Add(row);
                RectTransform rowRect = row.GetComponent<RectTransform>();
                rowRect.anchorMin = new Vector2(0.5f, 0.5f);
                rowRect.anchorMax = rowRect.anchorMin;
                rowRect.pivot = new Vector2(0.5f, 0.5f);
                rowRect.anchoredPosition = new Vector2(0f,
                    30f - fontSize * 2.5f - rowIndex * rowHeight);
                Text[] labels = new Text[count];
                float[] widths = new float[count];
                float totalWidth = 0f;
                for (int index = 0; index < count; index++) {
                    string name = names[start + index].Trim();
                    string caption = name + (index + 1 < count ? "," : "");
                    Text label = NativeUiFactory.CloneNativeText(lockText,
                        row.transform, "SkillName" + index, caption,
                        (int)fontSize, TextAnchor.MiddleLeft, Color.white);
                    if (label == null)
                        continue;
                    labels[index] = label;
                    DisableTuningTextOutline(label);
                    label.resizeTextForBestFit = false;
                    label.horizontalOverflow = HorizontalWrapMode.Overflow;
                    label.verticalOverflow = VerticalWrapMode.Overflow;
                    label.gameObject.SetActive(true);
                    widths[index] = iconSize + iconGap +
                        Mathf.Max(1f, label.preferredWidth + 2f);
                    totalWidth += widths[index];
                }
                totalWidth += (count - 1) * itemGap;
                rowRect.sizeDelta = new Vector2(totalWidth, rowHeight);
                float x = -totalWidth * 0.5f;
                for (int index = 0; index < count; index++) {
                    Text label = labels[index];
                    if (label == null)
                        continue;
                    RectTransform labelRect = label.rectTransform;
                    labelRect.anchorMin = new Vector2(0.5f, 0.5f);
                    labelRect.anchorMax = labelRect.anchorMin;
                    labelRect.pivot = new Vector2(0f, 0.5f);
                    labelRect.localScale = Vector3.one;
                    labelRect.sizeDelta = new Vector2(
                        widths[index] - iconSize - iconGap, rowHeight);
                    labelRect.anchoredPosition = new Vector2(
                        x + iconSize + iconGap, 0f);

                    Sprite sprite = RepairSkillsFeature.GetTuningRequirementIcon(
                        names[start + index].Trim());
                    if (sprite != null) {
                        GameObject iconRoot = NativeUiFactory.CreateUiObject(
                            "SkillIcon" + index, row.transform);
                        Image image = iconRoot.AddComponent<Image>();
                        image.sprite = sprite;
                        image.preserveAspect = true;
                        image.raycastTarget = false;
                        RectTransform iconRect =
                            iconRoot.GetComponent<RectTransform>();
                        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
                        iconRect.anchorMax = iconRect.anchorMin;
                        iconRect.pivot = new Vector2(0.5f, 0.5f);
                        bool isRestorer = names[start + index].Trim()
                            .EndsWith(" 6", StringComparison.Ordinal);
                        float displayedIconSize = iconSize *
                            (isRestorer ? 1.1f : 1f);
                        iconRect.sizeDelta = new Vector2(
                            displayedIconSize, displayedIconSize);
                        iconRect.anchoredPosition =
                            new Vector2(x + iconSize * 0.5f, 0f);
                    }
                    x += widths[index] + itemGap;
                }
            }
        }

        internal static void OnRepairSkillsChanged()
        {
            if (isActive)
                RefreshItems();
        }

        private static void RefreshItems()
        {
            if (activeWindow == null || !isActive)
                return;

            StopTuningAnimation();
            selectedItem = null;
            selectedTunedId = null;
            isTuningMinigameRunning = false;
            RefreshMinigameLabel();
            tuningVariants.Clear();
            tuningVariantIndex = 0;
            if (previousVariantButton != null)
                previousVariantButton.gameObject.SetActive(false);
            if (nextVariantButton != null)
                nextVariantButton.gameObject.SetActive(false);
            if (tunedPartCard != null)
                tunedPartCard.gameObject.SetActive(false);
            if (improvementsText != null)
                improvementsText.text = ModLocalization.Get("LOC_PartTuningBonuses");
            if (costText != null)
                costText.text = string.Empty;
            if (materialCostText != null)
                materialCostText.text = string.Empty;
            for (int index = 0; index < bonusValues.Length; index++) {
                if (bonusValues[index] != null)
                    bonusValues[index].text = string.Empty;
            }
            canTuneSelectedItem = false;
            eligibleEntries = null;

            string requirements = RepairSkillsFeature.GetMissingTuningRequirements();
            isSkillsLocked = !string.IsNullOrWhiteSpace(requirements);
            if (isSkillsLocked) {
                lockText.text = ModLocalization.Get(
                    "LOC_PartTuningRequirements");
                PositionLockText();
                ShowRequirements(requirements);
                SetLockedView(true);
                lockText.gameObject.SetActive(true);
                return;
            }

            GameManager manager = GlobalState.GameManager;
            if (manager == null)
                manager = Singleton<GameManager>.Instance;
            GameInventory catalog = Singleton<GameInventory>.Instance;
            Inventory inventory = manager != null ? manager.Inventory : null;
            if (catalog == null || inventory == null) {
                return;
            }

            Il2CppSystem.Collections.Generic.List<ChoosePartDownItem> entries =
                new Il2CppSystem.Collections.Generic.List<ChoosePartDownItem>();
            Il2CppSystem.Collections.Generic.List<Item> items = inventory.GetItems();
            for (int index = 0; index < items.Count; index++) {
                Item item = items[index];
                if (item == null || item.Condition < FullCondition ||
                    !TryGetTunedPart(catalog, item, out _, out _))
                    continue;
                entries.Add(new ChoosePartDownItem(item));
            }

            if (entries.Count == 0) {
                Transform noItemsLabel = activeWindow.transform.Find(
                    "ScrapProductionNoItems/NoItemsPage/Label");
                Text stockEmptyText = noItemsLabel != null
                    ? noItemsLabel.GetComponent<Text>() : null;
                lockText.text = stockEmptyText != null
                    ? stockEmptyText.text
                    : ModLocalization.Get("LOC_PartTuningNoParts");
                ShowRequirements(string.Empty);
                SetLockedView(true);
                PositionLockText();
                lockText.gameObject.SetActive(true);
                return;
            }

            SetLockedView(false);
            eligibleEntries = entries;
            ActivateMiniGameView();
            RefreshMinigameLabel();
            lockText.gameObject.SetActive(false);
            activeWindow.choosePartDownWindow.Show(entries, 0);
            RefreshSelectedPart();
        }

        internal static void OnDownItemSelected(ChoosePartDownWindow window)
        {
            if (isActive && activeWindow != null &&
                window == activeWindow.choosePartDownWindow)
                RefreshSelectedPart();
        }

        private static void RefreshSelectedPart()
        {
            if (isTuningMinigameRunning)
                return;
            selectedItem = null;
            selectedTunedId = null;
            canTuneSelectedItem = false;
            isTuningMinigameRunning = false;
            RefreshMinigameLabel();
            tuningVariants.Clear();
            tuningVariantIndex = 0;
            if (activeWindow == null || !isActive)
                return;

            int itemIndex = 0;
            ChoosePartDownItem entry =
                activeWindow.choosePartDownWindow.GetCurrentItem(out itemIndex);
            if (entry == null && eligibleEntries != null &&
                eligibleEntries.Count > 0)
                entry = eligibleEntries[0];
            Item item = entry != null && entry.BaseItem != null
                ? entry.BaseItem.TryCast<Item>() : null;
            GameInventory catalog = Singleton<GameInventory>.Instance;
            if (item == null || catalog == null ||
                !GetAvailableTuningVariants(catalog, item, tuningVariants)) {
                lockText.text = ModLocalization.Get("LOC_PartTuningSelectPart");
                lockText.gameObject.SetActive(true);
                return;
            }
            lockText.gameObject.SetActive(false);
            selectedItem = item;
            bool hasMultipleVariants = tuningVariants.Count > 1;
            if (previousVariantButton != null)
                previousVariantButton.gameObject.SetActive(hasMultipleVariants);
            if (nextVariantButton != null)
                nextVariantButton.gameObject.SetActive(hasMultipleVariants);
            RefreshTuningPreview(catalog);
            PositionNativeVariantButtons();
        }

        private static void RefreshTuningPreview(GameInventory catalog)
        {
            if (selectedItem == null || tuningVariantIndex < 0 ||
                tuningVariantIndex >= tuningVariants.Count)
                return;
            string tunedId = tuningVariants[tuningVariantIndex];
            PartProperty originalProperty =
                catalog.GetItemProperty(selectedItem.ID);
            PartProperty tunedProperty = catalog.GetItemProperty(tunedId);
            if (originalProperty == null || tunedProperty == null)
                return;
            selectedTunedId = tunedId;
            selectedCost = GetTuningCost(originalProperty, tunedProperty);
            selectedScrapCost = GetTuningMaterialCost(selectedCost);
            if (tunedPartCard != null) {
                Item preview = new Item(selectedItem);
                preview.NormalID = selectedItem.ID;
                preview.ID = tunedId;
                NativeUiFactory.FillNativeItemDetails(tunedPartCard, preview);
                tunedPartCard.gameObject.SetActive(true);
            }

            TuningPart originalTuning =
                catalog.GetTuningProperty(selectedItem.ID);
            TuningPart tunedTuning = catalog.GetTuningProperty(tunedId);
            float powerChange = (tunedTuning != null ? tunedTuning.Power : 0f) -
                (originalTuning != null ? originalTuning.Power : 0f);
            float brakesChange = tunedProperty.BrakesValue -
                originalProperty.BrakesValue;
            float tuningChange = tunedProperty.TuningValue -
                originalProperty.TuningValue;
            string property = null;
            float change = 0f;
            bool isBrakesBonus = false;
            if (Mathf.Abs(powerChange) > 0.001f) {
                property = ModLocalization.Get("LOC_PartTuningPower")
                    .ToLowerInvariant();
                change = powerChange;
            } else if (Mathf.Abs(brakesChange) > 0.001f) {
                property = ModLocalization.Get("LOC_PartTuningBrakes")
                    .ToLowerInvariant();
                change = brakesChange;
                isBrakesBonus = true;
            } else if (Mathf.Abs(tuningChange) > 0.001f) {
                property = ModLocalization.Get("LOC_PartTuningPower")
                    .ToLowerInvariant();
                change = tuningChange;
            }
            selectedBaseBonus = Mathf.Abs(change);
            Color bonusColor = isBrakesBonus ? Color.blue : Color.red;
            if (improvementsText != null) {
                improvementsText.text = property != null
                    ? ModLocalization.Get("LOC_PartTuningBonuses") + ": " + property
                    : ModLocalization.Get("LOC_PartTuningBonuses");
                improvementsText.color = bonusColor;
            }
            for (int index = 0; index < bonusValues.Length; index++) {
                float multiplier = GetTuningBonusMultiplier(index);
                if (bonusValues[index] != null) {
                    bonusValues[index].text =
                        FormatValue(selectedBaseBonus * multiplier) + "%";
                    bonusValues[index].color = bonusColor;
                }
            }
            bool canAfford = GlobalData.PlayerMoney >= selectedCost &&
                GlobalData.PlayerScraps >= selectedScrapCost;
            costText.supportRichText = true;
            costText.text = "<color=#FFFFFF>" +
                ModLocalization.Get("LOC_PartTuningCostLabel") +
                " ───────── </color>" + selectedCost.ToString("N0") + " CR";
            costText.color = GlobalData.PlayerMoney >= selectedCost
                ? new Color(1f, 0.9f, 0.08f, 1f)
                : new Color(1f, 0.32f, 0.26f, 1f);
            materialCostText.supportRichText = true;
            materialCostText.text =
                ModLocalization.Get("LOC_PartTuningRequiredMaterials") +
                " ──── " + selectedScrapCost.ToString("N0") + " ¾";
            Color originalColor = nativeMaterialCounterText != null
                ? nativeMaterialCounterText.color : materialCostText.color;
            if (nativeMaterialCounterText != null &&
                nativeMaterialCounterText.transform.parent != null) {
                Transform symbol = nativeMaterialCounterText.transform.parent.Find("Image");
                Text symbolText = symbol != null ? symbol.GetComponent<Text>() : null;
                if (symbolText != null)
                    originalColor = symbolText.color;
            }
            materialCostText.color = GlobalData.PlayerScraps >= selectedScrapCost
                ? originalColor : new Color(1f, 0.32f, 0.26f, 1f);
            materialCostText.canvasRenderer.SetColor(nativeMaterialCounterText != null
                ? nativeMaterialCounterText.canvasRenderer.GetColor() : Color.white);
            canTuneSelectedItem = canAfford;
        }

        internal static void UpdateTunedBrakeValue(Item item, Transform card)
        {
            if (item == null || card == null || item.tuningData.TuningValue <= 0f ||
                string.IsNullOrEmpty(item.NormalID))
                return;
            GameInventory catalog = Singleton<GameInventory>.Instance;
            PartProperty original = catalog != null
                ? catalog.GetItemProperty(item.NormalID) : null;
            PartProperty tuned = catalog != null
                ? catalog.GetItemProperty(item.ID) : null;
            if (original == null || tuned == null ||
                Mathf.Abs(tuned.BrakesValue - original.BrakesValue) <= 0.001f)
                return;
            string value = FormatValue(tuned.BrakesValue + item.tuningData.TuningValue);
            foreach (Text text in card.GetComponentsInChildren<Text>(true)) {
                if (text == null || text.name != "TuningValue")
                    continue;
                string label = text.text ?? string.Empty;
                int sizeTag = label.IndexOf("<size=", StringComparison.Ordinal);
                if (sizeTag >= 0) {
                    int start = label.IndexOf('>', sizeTag);
                    int end = start >= 0 ? label.IndexOf('<', start + 1) : -1;
                    if (end > start) {
                        text.text = label.Substring(0, start + 1) + value +
                            label.Substring(end);
                        continue;
                    }
                }
                text.text = value + "%";
            }
        }

        private static bool GetAvailableTuningVariants(GameInventory catalog,
            Item item, List<string> result)
        {
            result.Clear();
            if (item == null || string.IsNullOrEmpty(item.ID) ||
                item.ID.StartsWith("t_", StringComparison.Ordinal) ||
                catalog.GetItemProperty(item.ID) == null)
                return false;
            if (!string.IsNullOrEmpty(item.NormalID) &&
                !string.Equals(item.NormalID, item.ID, StringComparison.Ordinal) &&
                RepairabilityManager.IsConfiguredTuningVariant(item.NormalID,
                    item.ID))
                return false;

            string[] configured = RepairabilityManager.GetTuningVariants(item.ID);
            if (configured != null && configured.Length > 0) {
                foreach (string id in configured) {
                    if (string.IsNullOrEmpty(id) ||
                        string.Equals(id, item.ID, StringComparison.Ordinal) ||
                        !catalog.ExistsInPartProperty(id) ||
                        catalog.GetItemProperty(id) == null ||
                        result.Contains(id))
                        continue;
                    result.Add(id);
                }
            } else {
                string id = "t_" + item.ID;
                if (item.ID == "ecu_1" || item.ID == "ecu_2")
                    id += "_stage3";
                PartProperty tuned = catalog.GetItemProperty(id);
                if (tuned != null && catalog.ExistsInPartProperty(id)) {
                    TuningPart tuning = catalog.GetTuningProperty(id);
                    if (tuning != null || tuned.TuningValue != 0f ||
                        tuned.BrakesValue != 0f)
                        result.Add(id);
                }
            }
            return result.Count > 0;
        }

        private static int GetTuningCost(PartProperty original,
            PartProperty tuned)
        {
            PartTuningCreditCostLevel level = Main.SettingsEntry != null
                ? Main.SettingsEntry.Value.partTuningCreditCost
                : PartTuningCreditCostLevel.Cheap;
            double multiplier = level == PartTuningCreditCostLevel.Expensive ? 2d
                : level == PartTuningCreditCostLevel.Standard ? 1d : 0.5d;
            return Math.Max(1, (int)Math.Ceiling(
                Math.Max(0, tuned.Price - original.Price) * multiplier));
        }

        private static int GetTuningMaterialCost(int creditCost)
        {
            PartTuningMaterialCostLevel level = Main.SettingsEntry != null
                ? Main.SettingsEntry.Value.partTuningMaterialCost
                : PartTuningMaterialCostLevel.Medium;
            double multiplier = level == PartTuningMaterialCostLevel.High ? 0.10d
                : level == PartTuningMaterialCostLevel.Low ? 0.01d : 0.05d;
            return Math.Max(1, (int)Math.Ceiling(creditCost * multiplier));
        }

        private static float GetTuningBonusMultiplier(int grade)
        {
            if (grade == 0)
                return 1f;
            PartTuningBonusLevel level = Main.SettingsEntry != null
                ? Main.SettingsEntry.Value.partTuningBonusLevel
                : PartTuningBonusLevel.Small;
            switch (level) {
                case PartTuningBonusLevel.Large:
                    return grade == 2 ? 3f : 2f;
                case PartTuningBonusLevel.Medium:
                    return grade == 2 ? 2f : 1.5f;
                default:
                    return grade == 2 ? 1.5f : 1.25f;
            }
        }

        private static bool TryGetTunedPart(GameInventory catalog, Item item,
            out string tunedId, out int cost)
        {
            tunedId = null;
            cost = 0;
            List<string> candidates = new List<string>();
            if (!GetAvailableTuningVariants(catalog, item, candidates))
                return false;
            tunedId = candidates[0];
            cost = GetTuningCost(catalog.GetItemProperty(item.ID),
                catalog.GetItemProperty(tunedId));
            return true;
        }

        private static string FormatValue(float value)
        {
            return value.ToString("0.##");
        }

        private static void ApplyTuning(int tuningGrade)
        {
            if (!isActive || selectedItem == null ||
                !string.IsNullOrEmpty(
                    RepairSkillsFeature.GetMissingTuningRequirements()))
                return;

            GameManager manager = GlobalState.GameManager;
            if (manager == null)
                manager = Singleton<GameManager>.Instance;
            Inventory inventory = manager != null ? manager.Inventory : null;
            GameInventory catalog = Singleton<GameInventory>.Instance;
            if (inventory == null || catalog == null)
                return;
            List<string> currentOptions = new List<string>();
            if (!GetAvailableTuningVariants(catalog, selectedItem,
                    currentOptions) ||
                !currentOptions.Contains(selectedTunedId))
                return;
            PartProperty original = catalog.GetItemProperty(selectedItem.ID);
            PartProperty tuned = catalog.GetItemProperty(selectedTunedId);
            if (original == null || tuned == null)
                return;
            int cost = GetTuningCost(original, tuned);
            int scrapCost = GetTuningMaterialCost(cost);
            if (cost > GlobalData.PlayerMoney ||
                scrapCost > GlobalData.PlayerScraps || cost != selectedCost ||
                scrapCost != selectedScrapCost)
                return;
            string tunedId = selectedTunedId;

            Item upgraded = new Item(selectedItem);
            upgraded.NormalID = selectedItem.ID;
            upgraded.ID = tunedId;
            TuningData tuning = upgraded.tuningData;
            tuning.IsTuned = true;
            float multiplier = GetTuningBonusMultiplier(tuningGrade);
            tuning.TuningValue = selectedBaseBonus * (multiplier - 1f);
            upgraded.tuningData = tuning;
            UiIntegrationBridge.NotifyItemRemoved(selectedItem);
            inventory.Delete(selectedItem);
            inventory.Add(upgraded, false);
            GlobalData.AddPlayerMoney(-cost);
            GlobalData.AddPlayerScraps(-scrapCost);
            inventory.Save();
            RefreshBalance();
            pendingItemsRefreshFrame = Time.frameCount + 1;
        }

        internal static void ApplyTuningBadge(Item item,
            InventoryItem card)
        {
            if (item == null || card == null ||
                string.IsNullOrEmpty(item.NormalID) ||
                item.NormalID.StartsWith("t_", StringComparison.Ordinal))
                return;
            bool isTuned = item.ID.StartsWith("t_", StringComparison.Ordinal) ||
                RepairabilityManager.IsConfiguredTuningVariant(item.NormalID,
                    item.ID);
            if (!isTuned)
                return;

            GameInventory catalog = Singleton<GameInventory>.Instance;
            PartProperty original = catalog != null
                ? catalog.GetItemProperty(item.NormalID) : null;
            if (original == null)
                return;
            if (!string.IsNullOrEmpty(original.Brand) && card.brand != null) {
                Sprite brand = catalog.GetBrand(original.Brand);
                if (brand != null) {
                    card.brand.sprite = brand;
                    card.brand.gameObject.SetActive(true);
                }
            }
            if (card.inventoryItem != null)
                card.inventoryItem.sprite = GetTunedThumb(
                    catalog, item.ID, item.NormalID);
            if (card.tuningIcon != null)
                card.tuningIcon.gameObject.SetActive(true);
            UpdateTunedBrakeValue(item, card.transform);
        }

        private static Sprite GetTunedThumb(GameInventory catalog,
            string tunedId, string originalId)
        {
            if (!catalog.ExistsInPartProperty(tunedId))
                return catalog.GetThumb(originalId, true);
            Sprite tuned = catalog.GetThumb(tunedId, true);
            if (tuned != null && !IsMissingThumb(tuned))
                return tuned;
            return catalog.GetThumb(originalId, true);
        }

        private static bool IsMissingThumb(Sprite sprite)
        {
            if (sprite == null)
                return true;
            string name = sprite.name ?? string.Empty;
            return name.IndexOf("no_image", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("noimage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("no image", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Button CreateVariantButton(string name,
            Vector2 anchor, bool pointsLeft, int direction)
        {
            Button button = NativeUiFactory.CreateNativePartPageArrow(
                activeWindow.choosePartDownWindow, tabRoot.transform,
                name, pointsLeft, () => SwitchTuningVariant(direction));
            if (button == null)
                return null;
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(28f, 56f / 1.5f);
            button.gameObject.SetActive(false);
            return button;
        }

        private static void PositionNativeVariantButtons()
        {
            if (tunedPartCard == null || tabRoot == null)
                return;
            RectTransform card = tunedPartCard.GetComponent<RectTransform>();
            if (card == null)
                return;
            Bounds cardBounds;
            if (!NativeUiFactory.TryGetRectTransformBounds(card,
                    tabRoot.transform, out cardBounds))
                return;
            Vector3 leftCenter = new Vector3(cardBounds.min.x,
                cardBounds.center.y, 0f);
            Vector3 rightCenter = new Vector3(cardBounds.max.x,
                cardBounds.center.y, 0f);
            if (previousVariantButton != null) {
                RectTransform left = previousVariantButton.GetComponent<RectTransform>();
                left.localPosition = new Vector3(leftCenter.x - 13f,
                    leftCenter.y, 0f);
                left.SetAsLastSibling();
            }
            if (nextVariantButton != null) {
                RectTransform right = nextVariantButton.GetComponent<RectTransform>();
                right.localPosition = new Vector3(rightCenter.x + 13f,
                    rightCenter.y, 0f);
                right.SetAsLastSibling();
            }
        }

        private static void SwitchTuningVariant(int direction)
        {
            if (!isActive || isTuningMinigameRunning || selectedItem == null ||
                tuningVariants.Count <= 1)
                return;
            tuningVariantIndex = (tuningVariantIndex + direction +
                tuningVariants.Count) % tuningVariants.Count;
            GameInventory catalog = Singleton<GameInventory>.Instance;
            if (catalog != null)
                RefreshTuningPreview(catalog);
        }

        private static void OnMiniGameButtonClicked()
        {
            ToggleTuningMinigame();
        }

        private static void ToggleTuningMinigame()
        {
            if (!isActive || !canTuneSelectedItem ||
                Time.frameCount == lastMiniGameToggleFrame)
                return;
            lastMiniGameToggleFrame = Time.frameCount;
            if (isTuningMinigameRunning)
                FinishTuningMinigame();
            else
                StartTuningMinigame();
        }

        private static void RefreshMinigameLabel()
        {
            if (isViewLocked)
                return;
            if (miniGameStartText != null)
                miniGameStartText.gameObject.SetActive(!isTuningMinigameRunning);
            if (miniGameStartBackground != null) {
                miniGameStartBackground.gameObject.SetActive(true);
                Color color = miniGameStartIdleColor;
                if (isTuningMinigameRunning)
                    color.a = 0f;
                miniGameStartBackground.color = color;
            }
            if (miniGameCursor != null)
                miniGameCursor.gameObject.SetActive(isTuningMinigameRunning);
        }

        private static void PositionNativeFooter()
        {
            if (footerRoot == null || tunedPartCard == null)
                return;
            RectTransform footer = footerRoot.GetComponent<RectTransform>();
            RectTransform card = tunedPartCard.GetComponent<RectTransform>();
            if (footer == null || card == null)
                return;
            RectTransform firstHint = tuningHint != null &&
                tuningHint.Root != null
                ? tuningHint.Root.GetComponent<RectTransform>() : null;
            if (firstHint == null)
                return;
            Bounds hintBounds;
            Bounds cardBounds;
            if (!NativeUiFactory.TryGetRectTransformBounds(firstHint,
                    footer.parent, out hintBounds) ||
                !NativeUiFactory.TryGetRectTransformBounds(card,
                    footer.parent, out cardBounds))
                return;
            footer.localPosition += new Vector3(
                cardBounds.min.x - hintBounds.min.x, 0f, 0f);
        }

        private static int GetTuningGrade(Color color)
        {
            if (color.b > color.r && color.b >= color.g)
                return 2;
            if (color.g > color.r && color.g > color.b)
                return 1;
            return 0;
        }

        private static bool HasTuningMiniGame()
        {
            if (tuningMiniGame == null || tabRoot == null ||
                !tabRoot.activeInHierarchy || miniGameCursor == null ||
                miniGameStartBackground == null || nativeMinigameBars == null ||
                nativeMinigameBars.Length < 3)
                return false;
            foreach (Image bar in nativeMinigameBars) {
                if (bar == null)
                    return false;
            }
            return true;
        }

        private static void StartTuningMinigame()
        {
            if (!HasTuningMiniGame() || tuningMiniGame == null) {
                return;
            }
            try {
                miniGameCursor.gameObject.SetActive(true);
                tuningMiniGame.Start();
                HideNativeDescriptions();
                isTuningMinigameRunning = true;
                RefreshMinigameLabel();
            } catch (Exception exception) {
                StopTuningAnimation();
                ModLogger.Log("[GP-TUNING-ENGINE] Start failed: " +
                    exception, Types.LoggingLevels.Error);
            }
        }

        private static void FinishTuningMinigame()
        {
            if (tuningMiniGame == null || !isTuningMinigameRunning)
                return;
            Color color;
            bool hasMoved;
            try {
                hasMoved = tuningMiniGame.Finish(out _, out color);
            } catch (Exception exception) {
                ModLogger.Log("[GP-TUNING-ENGINE] Finish failed: " +
                    exception, Types.LoggingLevels.Error);
                StopTuningAnimation();
                return;
            }
            lastNativeResultFrame = Time.frameCount;
            int grade = hasMoved ? GetTuningGrade(color) : -1;
            isTuningMinigameRunning = false;
            RestoreIdleBars();
            RefreshMinigameLabel();
            HideNativeDescriptions();
            if (grade >= 0)
                ApplyTuning(grade);
        }

    }

    [HarmonyPatch(typeof(ScrapWindow), "Show")]
    internal static class PartTuningScrapShowPatch
    {
        private static void Postfix(ScrapWindow __instance, bool __result)
        {
            if (__result)
                PartTuningFeature.OnShow(__instance);
        }
    }

    [HarmonyPatch(typeof(ScrapWindow), "Hide")]
    internal static class PartTuningScrapHidePatch
    {
        private static void Prefix(ScrapWindow __instance)
        {
            PartTuningFeature.OnHide(__instance);
        }
    }

    [HarmonyPatch(typeof(ScrapWindow), "OnSelectedIconChange")]
    internal static class PartTuningNativeTabPatch
    {
        private static bool Prefix(ScrapWindow __instance, int __0)
        {
            return PartTuningFeature.OnTabChanged(__instance, __0);
        }

        private static void Postfix(ScrapWindow __instance, int __0)
        {
            if (__0 < 2)
                PartTuningFeature.OnNativeTabSelected(__instance);
        }
    }

    [HarmonyPatch(typeof(ScrapWindow), "HandleInput")]
    internal static class PartTuningHoldInputPatch
    {
        private static bool Prefix(ScrapWindow __instance)
        {
            return PartTuningFeature.HandleInputPrefix(__instance);
        }

        private static void Postfix(ScrapWindow __instance)
        {
            PartTuningFeature.TickInput(__instance);
        }
    }

    [HarmonyPatch(typeof(ItemHelper), "FillInventoryItem",
        new Type[] { typeof(Item), typeof(InventoryItem),
            typeof(ItemFillType), typeof(bool) })]
    internal static class PartTuningInventoryBadgePatch
    {
        private static void Postfix(Item __0, InventoryItem __1)
        {
            PartTuningFeature.ApplyTuningBadge(__0, __1);
        }
    }

    [HarmonyPatch(typeof(ItemHelper), "FillInventoryItemDetails",
        new Type[] { typeof(Item), typeof(InventoryItemDetails),
            typeof(bool), typeof(ChoosePartUpWindowType) })]
    internal static class PartTuningBrakeDetailsPatch
    {
        private static void Postfix(Item __0, InventoryItemDetails __1)
        {
            if (__1 != null)
                PartTuningFeature.UpdateTunedBrakeValue(__0, __1.transform);
        }
    }

    [HarmonyPatch(typeof(ItemHelper), "FillChoosePartDownItem")]
    internal static class PartTuningDownItemBadgePatch
    {
        private static void Postfix(ChoosePartDownItem __0, InventoryItem __1)
        {
            Item item = __0 != null && __0.BaseItem != null
                ? __0.BaseItem.TryCast<Item>() : null;
            PartTuningFeature.ApplyTuningBadge(item, __1);
        }
    }

    [HarmonyPatch(typeof(ChoosePartDownWindow), "OnItemSelect")]
    internal static class PartTuningItemSelectPatch
    {
        private static void Postfix(ChoosePartDownWindow __instance)
        {
            PartTuningFeature.OnDownItemSelected(__instance);
        }
    }
}

