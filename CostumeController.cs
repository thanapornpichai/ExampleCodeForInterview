using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using Quantum;
using RievelGame.API;
using RievelGame.Models;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RievelGame
{
    public class CostumeController : MonoBehaviour
    {
        [Header("Toggles")]
        [SerializeField] private Toggle[] typeToggles;
        [SerializeField] private Toggle[] costumeToggles;

        [Header("Header UI")]
        [SerializeField] private TMP_Text costumeHeadText, equipButtonText;
        [SerializeField] private TMP_Text[] costumeTypeText;
        [SerializeField] private Image costumeIcon;
        [SerializeField] private Image[] toggleCostumeIcon;
        [SerializeField] private Sprite[] costumeSprites;
        [SerializeField] private TMP_Text costumeToggleText, appearanceToggleText;
        [SerializeField] private Image previewToggleImage, backToggleImage;
        [SerializeField] private Sprite[] previewSprite, backSprite;
        [SerializeField] private Image[] previewAllImage, backAllImage;

        [Header("List & Detail")]
        [SerializeField] private Transform costumeContentParent;
        [SerializeField] private GameObject costumeItemPrefab;
        [SerializeField] private CostumeItemInfo costumeInfo;
        [SerializeField] private UnityEngine.UI.Button equipButton;
        [SerializeField] private CostumeEquipInfo[] costumeEquipDisplaysCostume;
        [SerializeField] private CostumeEquipInfo[] costumeEquipDisplaysAppearance;

        [Header("Preview Ribbon (optional)")]
        [SerializeField] private DOTweenAnimation costumeItemDotweenMove, costumeitemDotweenFade;
        [SerializeField] private RectTransform previewImageRect;
        [SerializeField] private Image previewImage;
        [SerializeField] private RectTransform previewBackRect;
        [SerializeField] private Image previewBackImage;
        [SerializeField] private UnityEngine.UI.Button previewModeButton;
        private bool isPreviewMode = true;
        [SerializeField] private float moveDuration = 0.3f;
        [SerializeField] private float fillDuration = 0.3f;

        [Header("Link")]
        [SerializeField] private CostumeManager costumeManager;
        [SerializeField] private CostumeSetting costumeSetting;
        [SerializeField] private ModelSelectSceneManager modelSelect;

        [Header("ItemInfo")]
        [SerializeField] private GameObject costumeItemInfo;

        [Header("Character Root (optional)")]
        [SerializeField] private Transform characterRoot;

        [Header("CopyNotification")]
        [SerializeField] private CanvasGroup copyCanvasGroup;
        [SerializeField] private TMP_Text copyText;
        private float fadeInDuration = 0.2f;
        private float stayDuration = 0.7f;
        private float fadeOutDuration = 0.2f;
        private Tween copyCurrentTween;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;

        private bool isPreview = false;
        private bool isBack = false;
        private int selectedIndex = -1;
        private bool preserveSelectionOnNextRefresh = false;
        private (bool isEmpty, int itemId) selectionSnapshot;

        private readonly List<CostumeItemData> costumeDisplays = new();

        private enum CostumeFilterType { Face, Head, Outfit, Back, Special, Weapon }
        private enum CostumeSortMode { Default, Rarity }
        private CostumeSortMode currentSortMode = CostumeSortMode.Default;

        private enum SortDirection { Descending, Ascending }
        private SortDirection currentSortDirection = SortDirection.Descending;

        private enum CostumeViewMode { Costume, Appearance }
        private CostumeViewMode currentViewMode = CostumeViewMode.Costume;

        private readonly Dictionary<CostumeType, int?> committedId = new();
        private readonly Dictionary<CostumeType, int?> previewId = new();
        private readonly HashSet<CostumeType> previewDirty = new();
        private readonly Dictionary<CostumeType, (bool isEmpty, int itemId)> lastSelectionByType = new();

        private void Awake()
        {
            TryResolveModelSelect();
        }

        private void Start()
        {
            if (GameInfo.DEBUG_MODE)
            {
                GameData.Player.InventoryManager.AddItem(221001);
                GameData.Player.InventoryManager.AddItem(224004);
                GameData.Player.InventoryManager.AddItem(234002);
                GameData.Player.InventoryManager.AddItem(256001);
            }

            InitCommittedIdsFromCostumeSetting();

            foreach (var kv in committedId.ToList())
                previewId[kv.Key] = kv.Value;

            SyncAllEquipDisplaysFromCommitted();
            ResetAllTypeSelectionsToEquipped();

            for (int i = 0; i < typeToggles.Length; i++)
            {
                int idx = i;
                typeToggles[i].onValueChanged.AddListener(isOn =>
                {
                    if (isOn)
                    {
                        selectionSnapshot = CaptureSelectionSnapshot();
                        preserveSelectionOnNextRefresh = true;
                        currentViewMode = (CostumeViewMode)idx;
                        RefreshCostumeDisplay();
                        costumeItemDotweenMove?.DORestart();
                        costumeitemDotweenFade?.DORestart();
                        UpdateTypeToggleInteractable();
                        UpdateHeaderToggleTextColors();
                        PlayToggleSound();
                    }
                });
            }

            for (int i = 0; i < costumeToggles.Length; i++)
            {
                int idx = i;
                costumeToggles[i].onValueChanged.AddListener(isOn =>
                {
                    if (isOn)
                    {
                        preserveSelectionOnNextRefresh = false;

                        OnCostumeToggleChanged(idx);
                        OnCostumeTypeSelected((CostumeFilterType)idx);

                        ForceSelectEmptyIndex0();

                        UpdateDetailFromCurrentSelection();
                        costumeItemDotweenMove?.DORestart();
                        costumeitemDotweenFade?.DORestart();
                        UpdateCostumeToggleInteractable();
                        PlayToggleSound();
                    }
                });
            }

            equipButton.onClick.AddListener(OnClickEquipSelectedItem);

            PreviewInitial(true);
            if (previewModeButton != null)
                previewModeButton.onClick.AddListener(OnPreviewModeButtonClick);

            ResetAllPreviewsToCommitted();

            ApplyInitialToggleState();
            costumeToggles[0].isOn = true;
            OnCostumeToggleChanged(0);
            UpdateTypeToggleVisuals();
            OnCostumeTypeSelected(CostumeFilterType.Face);

            StartCoroutine(Co_InitialPreview());
            StartCoroutine(Co_EnsureModelSelectReady());
        }

        private IEnumerator Co_InitialPreview()
        {
            costumeManager?.EnsureBaseBuilt();
            yield return null;

            isPreviewMode = true;
            ApplyPreviewVisualization();
        }

        private void ApplyInitialToggleState()
        {
            int typeIndex = Array.FindIndex(typeToggles, t => t != null && t.isOn);
            if (typeIndex < 0 && typeToggles != null && typeToggles.Length > 0) typeIndex = 0;

            if (typeIndex >= 0)
            {
                for (int i = 0; i < typeToggles.Length; i++)
                    typeToggles[i].SetIsOnWithoutNotify(i == typeIndex);

                currentViewMode = (CostumeViewMode)typeIndex;
                UpdateTypeToggleVisuals();
                UpdateHeaderToggleTextColors();
                UpdateTypeToggleInteractable();
            }

            int costumeIndex = Array.FindIndex(costumeToggles, t => t != null && t.isOn);
            if (costumeIndex < 0 && costumeToggles != null && costumeToggles.Length > 0) costumeIndex = 0;

            if (costumeIndex >= 0)
            {
                for (int i = 0; i < costumeToggles.Length; i++)
                    costumeToggles[i].SetIsOnWithoutNotify(i == costumeIndex);

                OnCostumeToggleChanged(costumeIndex);
                OnCostumeTypeSelected((CostumeFilterType)costumeIndex);

                ForceSelectEmptyIndex0();

                UpdateDetailFromCurrentSelection();
                UpdateCostumeToggleInteractable();

                costumeItemDotweenMove?.DORestart();
                costumeitemDotweenFade?.DORestart();
            }
        }

        private void UpdateTypeToggleInteractable()
        {
            for (int i = 0; i < typeToggles.Length; i++)
                typeToggles[i].interactable = !typeToggles[i].isOn;
        }

        private void UpdateCostumeToggleInteractable()
        {
            for (int i = 0; i < costumeToggles.Length; i++)
                costumeToggles[i].interactable = !costumeToggles[i].isOn;
        }

        private void UpdateHeaderToggleTextColors()
        {
            Color dark = new Color32(0x16, 0x16, 0x16, 0xFF);

            if (typeToggles[0].isOn)
            {
                costumeToggleText.color = dark;
                appearanceToggleText.color = Color.white;
            }
            else if (typeToggles[1].isOn)
            {
                costumeToggleText.color = Color.white;
                appearanceToggleText.color = dark;
            }
        }

        private void OnCostumeTypeSelected(CostumeFilterType filterType)
        {
            ClearCostumeDisplay();
            costumeDisplays.Clear();

            var currentType = ConvertToCostumeType(filterType);
            var allCostumes = Database
                .GetItems(ItemType.Costume)
                .OfType<Costume>()
                .Where(c => c.CostumeType == currentType)
                .ToList();

            var sorted = GetSortedCostumeList(allCostumes);

            {
                GameObject emptyObj = Instantiate(costumeItemPrefab, costumeContentParent);
                var loc = emptyObj.GetComponent<UnityEngine.Localization.PropertyVariants.GameObjectLocalizer>();
                if (loc) Destroy(loc);

                var emptyDisplay = emptyObj.GetComponent<CostumeItemData>();
                emptyDisplay.SetEmptyItem(true);
                emptyObj.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => OnSelectCostumeItem(0));
                costumeDisplays.Add(emptyDisplay);
            }

            int? equippedId = committedId.TryGetValue(currentType, out var cid) ? cid : null;

            for (int i = 0; i < sorted.Count; i++)
            {
                var obj = Instantiate(costumeItemPrefab, costumeContentParent);
                var display = obj.GetComponent<CostumeItemData>();

                var slot = new ItemSlot(
                    GameData.Player.InventoryManager,
                    sorted[i],
                    sorted[i].Id.ToString(),
                    1
                );

                bool hasInventory = GameData.Player.InventoryManager.Inventories
                    .Exists(inv => inv?.Item?.Id == sorted[i].Id);

                bool isEquipped = (equippedId != null && sorted[i].Id == equippedId.Value);

                display.SetItem(i + 1, slot, isEquipped, false, hasInventory);

                int index = i + 1;
                display.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() => OnSelectCostumeItem(index));

                costumeDisplays.Add(display);
            }

            UpdateEquipBadgesInList(currentType, useActivePreview: false);

            if (preserveSelectionOnNextRefresh)
            {
                if (lastSelectionByType.TryGetValue(currentType, out var lastSnap))
                {
                    int idx = FindIndexBySnapshot(lastSnap, currentType);
                    SelectIndexSafely(idx, applyPreview: false);
                }
                else
                {
                    int idx = FindIndexBySnapshot(selectionSnapshot, currentType);
                    SelectIndexSafely(idx, applyPreview: false);
                }
                preserveSelectionOnNextRefresh = false;
            }
            else
            {
                if (lastSelectionByType.TryGetValue(currentType, out var lastSnap))
                {
                    int idx = FindIndexBySnapshot(lastSnap, currentType);
                    SelectIndexSafely(idx, applyPreview: false);
                }
                else if (selectedIndex >= 0 && selectedIndex < costumeDisplays.Count)
                {
                    SelectIndexSafely(selectedIndex, applyPreview: false);
                }
                else
                {
                    EnsureSelectedFollowsEquipped(currentType);
                }
            }

            costumeManager?.EnsureBaseBuilt();
        }

        private void OnCostumeToggleChanged(int index)
        {
            costumeHeadText.text = index switch
            {
                0 => "Mask Costume",
                1 => "Head Costume",
                2 => "Outfit Costume",
                3 => "Back Costume",
                4 => "Special Costume",
                5 => "Weapon Costume",
                _ => ""
            };

            costumeIcon.sprite = costumeSprites[index];

            for (int i = 0; i < toggleCostumeIcon.Length; i++)
                toggleCostumeIcon[i].color = (i == index) ? new Color(0.956f, 0.898f, 0.208f, 1f) : new Color(1, 1, 1, 0.5f);
        }

        private void UpdateTypeToggleVisuals()
        {
            for (int i = 0; i < typeToggles.Length; i++)
            {
                var color = costumeTypeText[i].color;
                color.a = typeToggles[i].isOn ? 1f : 0.5f;
                costumeTypeText[i].color = color;
            }
        }

        private void UpdateDetailFromCurrentSelection()
        {
            bool hasSel = selectedIndex >= 0 && selectedIndex < costumeDisplays.Count;
            if (!hasSel)
            {
                costumeInfo.SetEmpty();
                costumeItemInfo.SetActive(false);
                return;
            }

            var cell = costumeDisplays[selectedIndex];
            var slot = cell.ItemSlot;

            if (slot?.Item == null)
            {
                costumeInfo.SetEmpty();
                costumeItemInfo.SetActive(false);
            }
            else
            {
                costumeItemInfo.SetActive(true);
                costumeInfo.SetInfo(slot, cell.IsEquipped);
            }
        }

        private void ClearCostumeDisplay()
        {
            foreach (Transform child in costumeContentParent)
                Destroy(child.gameObject);
        }

        private void OnSelectCostumeItem(int index, bool applyPreview = true)
        {
            if (index < 0 || index >= costumeDisplays.Count) return;

            for (int i = 0; i < costumeDisplays.Count; i++)
                costumeDisplays[i].SetSelected(i == index);

            selectedIndex = index;

            var cell = costumeDisplays[index];
            var selectedSlot = cell.ItemSlot;

            int activeIdx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (activeIdx >= 0)
            {
                var type = ConvertToCostumeType((CostumeFilterType)activeIdx);
                var slot = costumeDisplays[index].ItemSlot;
                lastSelectionByType[type] = (slot?.Item == null, slot?.Item?.Id ?? -1);
                int equippedIdx = FindEquippedIndexInList(type);

                if (selectedSlot == null)
                {
                    bool hasEquipped = (equippedIdx != 0);
                    equipButtonText.text = hasEquipped ? "Unequip" : "Equip";
                    equipButton.interactable = hasEquipped;
                }
                else
                {
                    bool isThisEquipped = (selectedIndex == equippedIdx);
                    equipButtonText.text = isThisEquipped ? "Equipped" : "Equip";
                    equipButton.interactable = !isThisEquipped && costumeDisplays[index].HasInventory;
                }

                if (selectedSlot?.Item is Costume cst)
                {
                    previewId[type] = cst.Id;
                    previewDirty.Add(type);

                    if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                    {
                        string skin = ResolveSkinName(cst.Name, type == CostumeType.Weapon)
                                      ?? ResolveSkinName(cst.PrefabPath, type == CostumeType.Weapon)
                                      ?? "Default";
                        costumeSetting?.SetPreviewCostumeName(type, skin);
                    }
                    else
                    {
                        costumeSetting?.SetPreviewCostumeName(type, (cst as Costume)?.PrefabPath);
                    }

                    if (isPreviewMode && applyPreview)
                        ApplyEquippedById(type, cst.Id, preview: true, applyVisual: true);
                }
                else if (selectedSlot == null)
                {
                    previewId[type] = null;
                    previewDirty.Add(type);

                    if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                        costumeSetting?.SetPreviewCostumeName(type, "Default");
                    else
                        costumeSetting?.SetPreviewCostumeName(type, null);

                    if (isPreviewMode && applyPreview)
                        ApplyEquippedById(type, null, preview: true, applyVisual: true);
                }
            }

            UpdateDetailFromCurrentSelection();
        }

        private void PreviewInitial(bool on)
        {
            isPreview = on;
            isBack = on;

            if (previewImageRect != null)
            {
                var pos = previewImageRect.anchoredPosition;
                previewImageRect.anchoredPosition = new Vector2(on ? 24f : -24f, pos.y);
            }

            if (previewImage != null)
            {
                previewImage.fillAmount = on ? 1f : 0f;
            }

            if (previewBackRect != null)
            {
                var pos = previewBackRect.anchoredPosition;
                previewBackRect.anchoredPosition = new Vector2(on ? 24f : -24f, pos.y);
            }

            if (previewBackImage != null)
            {
                previewBackImage.fillAmount = on ? 1f : 0f;
            }
        }

        public void PreviewClick()
        {
            
            isPreview = !isPreview;

            var newPos = new Vector2(isPreview ? 24f : -24f, previewImageRect.anchoredPosition.y);
            previewImageRect.DOAnchorPos(newPos, moveDuration);

            float targetFill = isPreview ? 1f : 0f;

            previewToggleImage.DOFade(0f, 0.1f).OnComplete(() =>
            {
                previewToggleImage.sprite = isPreview ? previewSprite[1] : previewSprite[0];
                previewToggleImage.DOFade(1f, 0.1f);
                foreach (Image pi in previewAllImage)
                    pi.color = isPreview ? new Color(1f, 1f, 1f, 1f) : new Color(0.5f, 0.5f, 0.5f, 0.5f);

                copyText.text = isPreview ? "Preview On" : "Preview Off";
                ShowNotification();
            });

            DOTween.To(() => previewImage.fillAmount, x => previewImage.fillAmount = x, targetFill, fillDuration);
        }

        private void OnPreviewModeButtonClick()
        {
            isPreviewMode = !isPreviewMode;

            selectionSnapshot = CaptureSelectionSnapshot();
            preserveSelectionOnNextRefresh = true;

            if (isPreviewMode)
            {
                ApplyPreviewVisualization();
            }
            else
            {
                ApplyCommittedVisualization();
            }

            RefreshCostumeDisplay();

            int idx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (idx >= 0)
            {
                var type = ConvertToCostumeType((CostumeFilterType)idx);
                UpdateEquipBadgesInList(type, useActivePreview: false);
            }
        }

        private void ApplyPreviewVisualization()
        {
            foreach (var kv in previewId)
            {
                var type = kv.Key;
                var id = kv.Value;

                if (id == null)
                {
                    costumeSetting?.SetPreviewCostumeName(type, null);
                    continue;
                }

                var c = FindCostumeById(id.Value);
                if (c == null)
                {
                    costumeSetting?.SetPreviewCostumeName(type, null);
                    continue;
                }

                if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                {
                    string skin = ResolveSkinName(c.Name, type == CostumeType.Weapon)
                                  ?? ResolveSkinName(c.PrefabPath, type == CostumeType.Weapon)
                                  ?? "Default";
                    costumeSetting?.SetPreviewCostumeName(type, skin);
                }
                else
                {
                    costumeSetting?.SetPreviewCostumeName(type, c.PrefabPath);
                }
            }

            costumeSetting?.EnablePreviewFlagsFromCurrentValues();
            costumeManager?.EnsureBaseBuilt();
            costumeManager?.RebuildBaseWithSnapshot(BuildSnapshotFromPreviewIds());
        }

        private void ApplyCommittedVisualization()
        {
            costumeSetting?.DisableAllPreviewFlags();

            var snap = BuildSnapshotFromCommittedIds();

            if (costumeSetting != null)
            {
                if (snap.TryGetValue(CostumeType.Outfit, out var outfitSkin))
                    costumeSetting.SetEquippedCostumeName(CostumeType.Outfit, outfitSkin);

                if (snap.TryGetValue(CostumeType.Weapon, out var weaponSkin))
                    costumeSetting.SetEquippedCostumeName(CostumeType.Weapon, weaponSkin);
            }

            costumeManager?.DetachCostume(CostumeType.Face);
            costumeManager?.DetachCostume(CostumeType.Head);
            costumeManager?.DetachCostume(CostumeType.Back);
            costumeManager?.DetachCostume(CostumeType.Special);

            costumeManager?.EnsureBaseBuilt();
            costumeManager?.RebuildBaseWithSnapshot(snap);

            if (snap.TryGetValue(CostumeType.Face, out var facePath) && !string.IsNullOrWhiteSpace(facePath))
                costumeManager?.AttachCostume(facePath, CostumeType.Face);

            if (snap.TryGetValue(CostumeType.Head, out var headPath) && !string.IsNullOrWhiteSpace(headPath))
                costumeManager?.AttachCostume(headPath, CostumeType.Head);

            if (snap.TryGetValue(CostumeType.Back, out var backPath) && !string.IsNullOrWhiteSpace(backPath))
                costumeManager?.AttachCostume(backPath, CostumeType.Back);

            if (snap.TryGetValue(CostumeType.Special, out var specialPath) && !string.IsNullOrWhiteSpace(specialPath))
                costumeManager?.AttachCostume(specialPath, CostumeType.Special);

            _ = costumeManager?.ChangeWeapon();
            PlayInitialAnimSafe();
        }


        public void PreviewBack()
        {
            isBack = !isBack;

            costumeSetting.ToogleCape(isBack);

            var newPos = new Vector2(isBack ? 24f : -24f, previewBackRect.anchoredPosition.y);
            previewBackRect.DOAnchorPos(newPos, moveDuration);

            float targetFill = isBack ? 1f : 0f;

            backToggleImage.DOFade(0f, 0.1f).OnComplete(() =>
            {
                backToggleImage.sprite = isBack ? backSprite[1] : backSprite[0];
                backToggleImage.DOFade(1f, 0.1f);
                foreach (Image bi in backAllImage)
                    bi.color = isBack ? new Color(1f, 1f, 1f, 1f) : new Color(0.5f, 0.5f, 0.5f, 0.5f);

                copyText.text = isBack ? "Cape On" : "Cape Off";
                ShowNotification();
            });

            DOTween.To(() => previewBackImage.fillAmount, x => previewBackImage.fillAmount = x, targetFill, fillDuration);
        }

        public void SelectCostumeToggle(int index)
        {
            if (index < 0 || index >= costumeToggles.Length)
            {
                Debug.LogWarning($"[CostumeToggle] Invalid index: {index}");
                return;
            }

            costumeToggles[index].isOn = true;
            OnCostumeToggleChanged(index);
            OnCostumeTypeSelected((CostumeFilterType)index);
            costumeInfo.SetEmpty();
            costumeItemDotweenMove?.DORestart();
            costumeitemDotweenFade?.DORestart();

            ForceSelectEmptyIndex0();
        }

        public void ResetToDefaultToggle()
        {
            RevertAllPreviews();

            int defaultIdx = 0;
            if (!costumeToggles[defaultIdx].isOn)
            {
                SelectCostumeToggle(defaultIdx);
            }
            else
            {
                RefreshCostumeDisplay();
                var type = ConvertToCostumeType((CostumeFilterType)defaultIdx);
                EnsureSelectedFollowsEquipped(type);
                ForceSelectEmptyIndex0();
            }
        }

        private void ResetAllTypeSelectionsToEquipped()
        {
            var all = new[]
            {
                CostumeType.Face, CostumeType.Head, CostumeType.Outfit,
                CostumeType.Back, CostumeType.Special, CostumeType.Weapon
            };

            foreach (var t in all)
            {
                var id = committedId.TryGetValue(t, out var v) ? v : null;
                if (id != null)
                    lastSelectionByType[t] = (false, id.Value);
                else
                    lastSelectionByType[t] = (true, -1);
            }
        }

        private void ResetAllPreviewsToCommitted()
        {
            var all = new[]
            {
                CostumeType.Face, CostumeType.Head, CostumeType.Outfit,
                CostumeType.Back, CostumeType.Special, CostumeType.Weapon
            };

            foreach (var t in all)
            {
                var id = committedId.TryGetValue(t, out var v) ? v : null;
                previewId[t] = id;

                if (id == null)
                {
                    if (t == CostumeType.Outfit || t == CostumeType.Weapon)
                        costumeSetting?.SetPreviewCostumeName(t, "Default");
                    else
                        costumeSetting?.SetPreviewCostumeName(t, null);
                }
                else
                {
                    var c = FindCostumeById(id.Value);
                    if (c != null)
                    {
                        if (t == CostumeType.Outfit || t == CostumeType.Weapon)
                        {
                            string skin = ResolveSkinName(c.Name, t == CostumeType.Weapon)
                                          ?? ResolveSkinName(c.PrefabPath, t == CostumeType.Weapon)
                                          ?? "Default";
                            costumeSetting?.SetPreviewCostumeName(t, skin);
                        }
                        else
                        {
                            costumeSetting?.SetPreviewCostumeName(t, c.PrefabPath);
                        }
                    }
                }
            }

            previewDirty.Clear();
        }

        private void RefreshCostumeDisplay()
        {
            int idx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (idx >= 0) OnCostumeTypeSelected((CostumeFilterType)idx);
        }

        public void OnClickEquipSelectedItem()
        {
            if (selectedIndex < 0 || selectedIndex >= costumeDisplays.Count) return;

            int activeIdx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (activeIdx < 0) return;

            var type = ConvertToCostumeType((CostumeFilterType)activeIdx);
            var cell = costumeDisplays[selectedIndex];
            var selectedSlot = cell.ItemSlot;
            int equippedIdx = FindEquippedIndexInList(type);

            if (selectedSlot == null)
            {
                bool hasEquipped = (equippedIdx != 0);
                if (!hasEquipped) return;

                if (!isPreviewMode)
                {
                    DirectUnequipWithoutPreview(type);
                    return;
                }

                previewId[type] = null;
                ApplyEquippedById(type, null, preview: true, applyVisual: true);
                previewDirty.Add(type);

                committedId[type] = null;
                ApplyEquippedById(type, null, preview: false, applyVisual: false);

                SelectIndexSafely(0, false);
                equipButtonText.text = "Equip";
                UpdateEquipDisplay(type, null);
                UpdateEquipBadgesInList(type);

                new UnequipAppearanceAPI(type).Execute(
                    _ => { },
                    (code, msg) =>
                    {
                        Debug.LogWarning($"[UnequipAppearanceAPI] Failed: {code} {msg}");
                        RevertPreview(type);
                        var inv = GetEquippedInventoryForType(type);
                        UpdateEquipDisplay(type, inv);
                        UpdateEquipBadgesInList(type);
                        equipButtonText.text = (inv == null) ? "Equip" : "Equipped";
                    }
                );
                return;
            }

            var selectedCostume = selectedSlot.Item as Costume;
            if (selectedCostume == null) return;

            bool isAlreadyEquipped = (selectedIndex == equippedIdx);
            if (isAlreadyEquipped) return;

            foreach (var d in costumeDisplays)
                if (d.ItemSlot?.Item is Costume c && c.CostumeType == type) d.SetEquipped(false);

            if (!isPreviewMode)
            {
                DirectEquipWithoutPreview(type, selectedCostume);
                return;
            }

            previewId[type] = selectedCostume.Id;
            ApplyEquippedById(type, selectedCostume.Id, preview: true, applyVisual: true);
            previewDirty.Add(type);

            committedId[type] = selectedCostume.Id;
            ApplyEquippedById(type, selectedCostume.Id, preview: false, applyVisual: false);

            if (type == CostumeType.Weapon)
                PlayInitialAnimSafe();

            EnsureSelectedFollowsEquipped(type);

            var invCommitted = GetEquippedInventoryForType(type);
            UpdateEquipDisplay(type, invCommitted);
            UpdateEquipBadgesInList(type);
            equipButtonText.text = "Equipped";

            new EquipAppearanceAPI(selectedCostume).Execute(
                _ => { },
                (code, msg) =>
                {
                    Debug.LogWarning($"[EquipAppearanceAPI] Failed: {code} {msg}");
                    RevertPreview(type);

                    var inv = GetEquippedInventoryForType(type);
                    UpdateEquipDisplay(type, inv);
                    UpdateEquipBadgesInList(type);
                    equipButtonText.text = (inv == null) ? "Equip" : "Equipped";
                }
            );
        }

        private void DirectEquipWithoutPreview(CostumeType type, Costume selectedCostume)
        {
            if (selectedCostume == null) return;

            committedId[type] = selectedCostume.Id;
            previewId[type] = selectedCostume.Id;

            ApplyEquippedById(type, selectedCostume.Id, preview: false, applyVisual: true);

            EnsureSelectedFollowsEquipped(type);
            var inv = GetEquippedInventoryForType(type);
            UpdateEquipDisplay(type, inv);
            UpdateEquipBadgesInList(type);
            equipButtonText.text = "Equipped";

            new EquipAppearanceAPI(selectedCostume).Execute(
                _ => { },
                (code, msg) =>
                {
                    Debug.LogWarning($"[DirectEquipWithoutPreview] API failed: {code} {msg}");
                    RevertPreview(type);
                    var currInv = GetEquippedInventoryForType(type);
                    UpdateEquipDisplay(type, currInv);
                    UpdateEquipBadgesInList(type);
                    equipButtonText.text = (currInv == null) ? "Equip" : "Equipped";
                });
        }

        private void DirectUnequipWithoutPreview(CostumeType type)
        {
            committedId[type] = null;
            previewId[type] = null;

            ApplyEquippedById(type, null, preview: false, applyVisual: true);

            SelectIndexSafely(0, applyPreview: false);
            UpdateEquipDisplay(type, null);
            UpdateEquipBadgesInList(type);
            equipButtonText.text = "Equip";

            new UnequipAppearanceAPI(type).Execute(
                _ => { },
                (code, msg) =>
                {
                    Debug.LogWarning($"[DirectUnequipWithoutPreview] API failed: {code} {msg}");
                    RevertPreview(type);
                    var currInv = GetEquippedInventoryForType(type);
                    UpdateEquipDisplay(type, currInv);
                    UpdateEquipBadgesInList(type);
                    equipButtonText.text = (currInv == null) ? "Equip" : "Equipped";
                });
        }

        private void UpdateEquipDisplay(CostumeType costumeType, PlayerInventory inventory)
        {
            int typeIndex = GetCostumeTypeIndex(costumeType);
            if (typeIndex < 0) return;

            var targets = currentViewMode == CostumeViewMode.Costume
                ? costumeEquipDisplaysCostume
                : costumeEquipDisplaysAppearance;

            if (inventory != null && inventory.Item != null)
                targets[typeIndex].SetEquipItem(inventory);
            else
                targets[typeIndex].SetEmptyEquipItem();
        }

        private List<Costume> GetSortedCostumeList(List<Costume> allCostumes)
        {
            return currentSortMode switch
            {
                CostumeSortMode.Rarity =>
                    currentSortDirection == SortDirection.Descending
                        ? allCostumes.OrderByDescending(c => c.ItemRarityIndex).ToList()
                        : allCostumes.OrderBy(c => c.ItemRarityIndex).ToList(),

                _ =>
                    currentSortDirection == SortDirection.Descending
                        ? allCostumes.OrderByDescending(c =>
                            GameData.Player.InventoryManager.Inventories.Exists(inv => inv?.Item?.Id == c.Id)).ToList()
                        : allCostumes.OrderBy(c =>
                            GameData.Player.InventoryManager.Inventories.Exists(inv => inv?.Item?.Id == c.Id)).ToList()
            };
        }

        public void SetSortModeDefault()
        {
            currentSortMode = CostumeSortMode.Default;
            RefreshCostumeDisplay();
        }

        public void SetSortModeRarity()
        {
            currentSortMode = CostumeSortMode.Rarity;
            RefreshCostumeDisplay();
        }

        public void ToggleSortDirection()
        {
            currentSortDirection = (currentSortDirection == SortDirection.Descending)
                ? SortDirection.Ascending
                : SortDirection.Descending;

            RefreshCostumeDisplay();
        }

        private Costume FindCostumeById(int id)
        {
            return Database.GetItems(ItemType.Costume)
                .OfType<Costume>()
                .FirstOrDefault(c => c.Id == id);
        }

        private void ApplyEquippedById(CostumeType type, int? itemId, bool preview, bool applyVisual = true)
        {
            if (itemId == null || itemId <= 0)
            {
                if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                {
                    if (preview) costumeSetting?.SetPreviewCostumeName(type, "Default");
                    else costumeSetting?.SetEquippedCostumeName(type, "Default");

                    if (applyVisual)
                    {
                        if (type == CostumeType.Weapon)
                        {
                            _ = costumeManager?.ChangeWeapon();
                            PlayInitialAnimSafe();
                        }
                        else
                        {
                            costumeManager?.RebuildBaseWithSnapshot(preview
                                ? BuildSnapshotFromPreviewIds()
                                : BuildSnapshotFromCommittedIds());
                        }
                    }
                }
                else
                {
                    if (preview) costumeSetting?.SetPreviewCostumeName(type, null);
                    else costumeSetting?.SetEmptyCostume(type);

                    if (applyVisual)
                        costumeManager?.DetachCostume(type);
                }
                return;
            }

            var c = FindCostumeById(itemId.Value);
            if (c == null) return;

            if (type == CostumeType.Outfit || type == CostumeType.Weapon)
            {
                string skin = ResolveSkinName(c.Name, type == CostumeType.Weapon)
                              ?? ResolveSkinName(c.PrefabPath, type == CostumeType.Weapon)
                              ?? "Default";

                if (preview) costumeSetting?.SetPreviewCostumeName(type, skin);
                else costumeSetting?.SetEquippedCostumeName(type, skin);

                if (!applyVisual) return;

                var localizers = costumeManager ?
                    costumeManager.GetComponentsInChildren<UnityEngine.Localization.PropertyVariants.GameObjectLocalizer>(true) : null;
                if (localizers != null) foreach (var l in localizers) l.enabled = false;

                if (type == CostumeType.Weapon)
                {
                    _ = costumeManager?.ChangeWeapon();
                    if (localizers != null) foreach (var l in localizers) l.enabled = true;

                    PlayInitialAnimSafe();
                }
                else
                {
                    costumeManager?.RebuildBaseWithSnapshot(preview ? BuildSnapshotFromPreviewIds()
                                                                    : BuildSnapshotFromCommittedIds());
                    if (localizers != null) foreach (var l in localizers) l.enabled = true;
                }
            }
            else
            {
                var path = c.PrefabPath;
                if (preview) costumeSetting?.SetPreviewCostumeName(type, path);
                else costumeSetting?.SetEquippedCostumeName(type, path);

                if (!applyVisual) return;

                var localizers = costumeManager ?
                    costumeManager.GetComponentsInChildren<UnityEngine.Localization.PropertyVariants.GameObjectLocalizer>(true) : null;
                if (localizers != null) foreach (var l in localizers) l.enabled = false;

                costumeManager?.AttachCostume(path, type);

                if (localizers != null) foreach (var l in localizers) l.enabled = true;
            }
        }

        private Dictionary<CostumeType, string> BuildSnapshotFromCommittedIds()
        {
            var map = new Dictionary<CostumeType, string>();
            foreach (var kv in committedId)
            {
                var type = kv.Key;
                var id = kv.Value;

                if (id == null)
                {
                    map[type] = (type == CostumeType.Outfit || type == CostumeType.Weapon) ? "Default" : null;
                    continue;
                }

                var c = FindCostumeById(id.Value);
                if (c == null)
                {
                    map[type] = (type == CostumeType.Outfit || type == CostumeType.Weapon) ? "Default" : null;
                    continue;
                }

                if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                {
                    map[type] = ResolveSkinName(c.Name, type == CostumeType.Weapon)
                                ?? ResolveSkinName(c.PrefabPath, type == CostumeType.Weapon)
                                ?? "Default";
                }
                else
                {
                    map[type] = c.PrefabPath;
                }
            }
            return map;
        }

        private Dictionary<CostumeType, string> BuildSnapshotFromPreviewIds()
        {
            var map = new Dictionary<CostumeType, string>();
            foreach (var kv in previewId)
            {
                var type = kv.Key;
                var id = kv.Value;

                if (id == null)
                {
                    map[type] = (type == CostumeType.Outfit || type == CostumeType.Weapon) ? "Default" : null;
                    continue;
                }

                var c = FindCostumeById(id.Value);
                if (c == null)
                {
                    map[type] = (type == CostumeType.Outfit || type == CostumeType.Weapon) ? "Default" : null;
                    continue;
                }

                if (type == CostumeType.Outfit || type == CostumeType.Weapon)
                {
                    map[type] = ResolveSkinName(c.Name, type == CostumeType.Weapon)
                                ?? ResolveSkinName(c.PrefabPath, type == CostumeType.Weapon)
                                ?? "Default";
                }
                else
                {
                    map[type] = c.PrefabPath;
                }
            }
            return map;
        }

        private void RevertPreview(CostumeType type)
        {
            if (!previewDirty.Contains(type)) return;

            var committed = committedId.TryGetValue(type, out var v) ? v : null;

            previewId[type] = committed;

            var localizers = costumeManager
                ? costumeManager.GetComponentsInChildren<UnityEngine.Localization.PropertyVariants.GameObjectLocalizer>(true)
                : null;

            if (localizers != null) foreach (var l in localizers) l.enabled = false;

            ApplyEquippedById(type, committed, preview: true, applyVisual: true);

            if (localizers != null) foreach (var l in localizers) l.enabled = true;

            previewDirty.Remove(type);
        }

        private void RevertAllPreviews()
        {
            if (previewDirty.Count == 0) return;

            foreach (var t in previewDirty.ToList())
                previewId[t] = committedId.TryGetValue(t, out var v) ? v : null;

            previewDirty.Clear();
        }


        private int GetCostumeTypeIndex(CostumeType costumeType) => costumeType switch
        {
            CostumeType.Face => 0,
            CostumeType.Head => 1,
            CostumeType.Outfit => 2,
            CostumeType.Back => 3,
            CostumeType.Special => 4,
            CostumeType.Weapon => 5,
            _ => -1
        };

        private CostumeType ConvertToCostumeType(CostumeFilterType filterType) => filterType switch
        {
            CostumeFilterType.Face => CostumeType.Face,
            CostumeFilterType.Head => CostumeType.Head,
            CostumeFilterType.Outfit => CostumeType.Outfit,
            CostumeFilterType.Back => CostumeType.Back,
            CostumeFilterType.Special => CostumeType.Special,
            CostumeFilterType.Weapon => CostumeType.Weapon,
            _ => CostumeType.Face
        };

        private PlayerInventory GetEquippedInventoryForType(CostumeType costumeType)
        {
            if (committedId.TryGetValue(costumeType, out var id) && id != null)
            {
                return GameData.Player?.InventoryManager?.Inventories?
                       .FirstOrDefault(inv => inv?.Item?.Id == id.Value);
            }

            var targets = currentViewMode == CostumeViewMode.Costume
                ? costumeEquipDisplaysCostume
                : costumeEquipDisplaysAppearance;

            int idx = GetCostumeTypeIndex(costumeType);
            if (idx >= 0 && idx < targets.Length && targets[idx]?.Inventory != null)
                return targets[idx].Inventory;

            return null;
        }

        private void UpdateEquipBadgesInList(CostumeType costumeType, bool useActivePreview = false, bool highlightEmptyWhenNone = true)
        {
            int? id = (useActivePreview ? previewId : committedId).TryGetValue(costumeType, out var v) ? v : null;

            foreach (var d in costumeDisplays)
            {
                if (d?.ItemSlot?.Item is Costume c && c.CostumeType == costumeType)
                {
                    d.SetEquipped(id != null && c.Id == id.Value);
                }
                else if (d?.ItemSlot == null)
                {
                    d?.SetEquipped(id == null && highlightEmptyWhenNone);
                }
                else
                {
                    d.SetEquipped(false);
                }
            }
        }

        private void EnsureSelectedFollowsEquipped(CostumeType costumeType)
        {
            int idx = FindEquippedIndexInList(costumeType);
            SelectIndexSafely(idx, applyPreview: false);
        }

        private int FindEquippedIndexInList(CostumeType costumeType)
        {
            int? targetId = committedId.TryGetValue(costumeType, out var id) ? id : null;
            if (targetId == null) return 0;

            for (int i = 0; i < costumeDisplays.Count; i++)
            {
                var slot = costumeDisplays[i].ItemSlot;
                if (slot?.Item is Costume c && c.CostumeType == costumeType && c.Id == targetId.Value)
                    return i;
            }
            return 0;
        }

        private void SelectIndexSafely(int index, bool applyPreview = false)
        {
            index = Mathf.Clamp(index, 0, Mathf.Max(0, costumeDisplays.Count - 1));
            OnSelectCostumeItem(index, applyPreview);
        }

        private void ForceSelectEmptyIndex0()
        {
            if (costumeDisplays == null || costumeDisplays.Count == 0) return;
            SelectIndexSafely(0, applyPreview: false);
        }

        private string ResolveSkinName(string any, bool isWeapon)
        {
            if (string.IsNullOrWhiteSpace(any)) return null;

            if (Enum.TryParse<SkinName>(any, true, out var parsed))
                return parsed.ToString();

            if (costumeSetting != null &&
                costumeSetting.CharacterSkinAssets != null &&
                costumeSetting.CharacterSkinAssets.TryGetValue(costumeSetting.CharacterName, out var dict) &&
                dict != null)
            {
                string hay = any.ToLowerInvariant();

                foreach (var kv in dict)
                {
                    var skin = kv.Key;
                    var entry = kv.Value;
                    string skinName = skin.ToString().ToLowerInvariant();

                    if (hay.Contains(skinName))
                        return skin.ToString();
                }
            }

            return null;
        }

        private (bool isEmpty, int itemId) CaptureSelectionSnapshot()
        {
            if (selectedIndex < 0 || selectedIndex >= costumeDisplays.Count)
                return (true, -1);

            var slot = costumeDisplays[selectedIndex].ItemSlot;
            return (slot?.Item == null, slot?.Item?.Id ?? -1);
        }

        private int FindIndexBySnapshot((bool isEmpty, int itemId) snap, CostumeType type)
        {
            if (snap.isEmpty) return 0;

            for (int i = 0; i < costumeDisplays.Count; i++)
            {
                var slot = costumeDisplays[i].ItemSlot;
                if (slot?.Item is Costume c && c.CostumeType == type && c.Id == snap.itemId)
                    return i;
            }
            return 0;
        }

        public void OnClickOpen()
        {
            ResetAllPreviewsToCommitted();

            isPreviewMode = true;
            ApplyCommittedVisualization();

            if (typeToggles != null && typeToggles.Length > 0)
            {
                for (int i = 0; i < typeToggles.Length; i++)
                    typeToggles[i].SetIsOnWithoutNotify(i == 0);

                currentViewMode = CostumeViewMode.Costume;
                UpdateTypeToggleVisuals();
                UpdateHeaderToggleTextColors();
                UpdateTypeToggleInteractable();
            }

            if (costumeToggles != null && costumeToggles.Length > 0)
            {
                for (int i = 0; i < costumeToggles.Length; i++)
                    costumeToggles[i].SetIsOnWithoutNotify(i == 0);

                OnCostumeToggleChanged(0);
                UpdateCostumeToggleInteractable();
            }

            ResetAllTypeSelectionsToEquipped();

            RefreshCostumeDisplay();

            ForceSelectEmptyIndex0();

            int idx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (idx < 0) idx = 0;
            var type = ConvertToCostumeType((CostumeFilterType)idx);
            lastSelectionByType[type] = (true, -1);

            UpdateEquipBadgesInList(type, useActivePreview: false);

            PreviewInitial(true);  
            if (previewToggleImage != null)
            {
                previewToggleImage.sprite = previewSprite[1];
                foreach (var pi in previewAllImage)
                    pi.color = new Color(1f, 1f, 1f, 1f);
            }
            if (backToggleImage != null)
            {
                backToggleImage.sprite = backSprite[1];
                foreach (var bi in backAllImage)
                    bi.color = new Color(1f, 1f, 1f, 1f);
            }
        }

        public void OnClickClose()
        {
            RevertAllPreviews();
            ApplyCommittedVisualization();

            int idx = Array.FindIndex(costumeToggles, t => t.isOn);
            if (idx >= 0)
            {
                var type = ConvertToCostumeType((CostumeFilterType)idx);
                UpdateEquipBadgesInList(type, useActivePreview: false);
            }

            selectionSnapshot = CaptureSelectionSnapshot();
            preserveSelectionOnNextRefresh = true;
            RefreshCostumeDisplay();
        }

        private void SyncAllEquipDisplaysFromCommitted()
        {
            var types = new[]
            {
                CostumeType.Face, CostumeType.Head, CostumeType.Outfit,
                CostumeType.Back, CostumeType.Special, CostumeType.Weapon
            };

            foreach (var t in types)
            {
                var inv = GetEquippedInventoryForType(t);
                UpdateEquipDisplay(t, inv);
            }
        }

        private void InitCommittedIdsFromCostumeSetting()
        {
            committedId[CostumeType.Face] = FindIdBySetting(CostumeType.Face);
            committedId[CostumeType.Head] = FindIdBySetting(CostumeType.Head);
            committedId[CostumeType.Outfit] = FindIdBySetting(CostumeType.Outfit);
            committedId[CostumeType.Back] = FindIdBySetting(CostumeType.Back);
            committedId[CostumeType.Special] = FindIdBySetting(CostumeType.Special);
            committedId[CostumeType.Weapon] = FindIdBySetting(CostumeType.Weapon);
        }

        private int? FindIdBySetting(CostumeType type)
        {
            if (costumeSetting == null) return null;

            if (type == CostumeType.Outfit || type == CostumeType.Weapon)
            {
                var skin = type == CostumeType.Outfit ? costumeSetting?.OutfitItemName.ToString()
                                                      : costumeSetting?.WeaponItemName.ToString();
                if (string.IsNullOrWhiteSpace(skin)) return null;

                var c = Database.GetItems(ItemType.Costume).OfType<Costume>()
                    .FirstOrDefault(x =>
                        (x.CostumeType == type) &&
                        ((x.Name?.IndexOf(skin, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                         (x.PrefabPath?.IndexOf(skin, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0));

                return c?.Id;
            }
            else
            {
                string key = type switch
                {
                    CostumeType.Face => costumeSetting?.FaceItemName,
                    CostumeType.Head => costumeSetting?.HeadItemName,
                    CostumeType.Back => costumeSetting?.BackItemName,
                    CostumeType.Special => costumeSetting?.SpecialItemName,
                    _ => null
                };
                if (string.IsNullOrWhiteSpace(key)) return null;

                var c = Database.GetItems(ItemType.Costume).OfType<Costume>()
                    .FirstOrDefault(x =>
                        x.CostumeType == type &&
                        (string.Equals(x.PrefabPath, key, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(x.Name, key, StringComparison.OrdinalIgnoreCase)));
                return c?.Id;
            }
        }

        private void PlayToggleSound()
        {
            if (audioSource != null)
                audioSource.Play();
        }

        public void ShowNotification()
        {
            copyCurrentTween?.Kill();

            Sequence seq = DOTween.Sequence();
            seq.Append(copyCanvasGroup.DOFade(1f, fadeInDuration));
            seq.AppendInterval(stayDuration);
            seq.Append(copyCanvasGroup.DOFade(0f, fadeOutDuration));

            copyCurrentTween = seq;
        }

        private bool TryResolveModelSelect()
        {
            if (modelSelect != null) return true;

            if (characterRoot != null)
            {
                modelSelect = characterRoot.GetComponentInChildren<ModelSelectSceneManager>(true);
                if (modelSelect != null) return true;
            }

            if (costumeManager != null)
            {
                modelSelect = costumeManager.GetComponentInChildren<ModelSelectSceneManager>(true);
                if (modelSelect != null) return true;
            }

            modelSelect = GetComponentInChildren<ModelSelectSceneManager>(true);
            if (modelSelect != null) return true;

            modelSelect = GetComponentInParent<ModelSelectSceneManager>(true);
            if (modelSelect != null) return true;

            return false;
        }

        private IEnumerator Co_EnsureModelSelectReady()
        {
            for (int i = 0; i < 60 && !TryResolveModelSelect(); i++)
                yield return null;

            if (modelSelect == null)
                modelSelect = FindObjectOfType<ModelSelectSceneManager>(true);
        }

        public void PlayInitialAnimSafe()
        {
            if (modelSelect == null) TryResolveModelSelect();
            if (modelSelect != null)
                modelSelect.PlayAnimationIndex0AndRestartLoop();
        }

        public void OpenAndSelectByItemId(CostumeType type, int itemId, bool applyPreview = false)
        {
            OnClickOpen();

            StartCoroutine(Co_ForceSwitchAndSelect(type, itemId, applyPreview));
        }

        private IEnumerator Co_ForceSwitchAndSelect(CostumeType type, int itemId, bool applyPreview)
        {
            yield return null;

            int typeIdx = GetCostumeTypeIndex(type);
            ForceSwitchCostumeToggle(typeIdx);

            int targetIndex = FindIndexByItemId(type, itemId);

            SelectIndexSafely(targetIndex, applyPreview);

            UpdateDetailFromCurrentSelection();
            UpdateEquipBadgesInList(type, useActivePreview: false);
        }

        private void ForceSwitchCostumeToggle(int index)
        {
            if (costumeToggles == null || costumeToggles.Length == 0) return;
            index = Mathf.Clamp(index, 0, costumeToggles.Length - 1);

            foreach (var t in costumeToggles)
                t.onValueChanged.RemoveAllListeners();

            for (int i = 0; i < costumeToggles.Length; i++)
                costumeToggles[i].SetIsOnWithoutNotify(false);

            costumeToggles[index].SetIsOnWithoutNotify(true);

            OnCostumeToggleChanged(index);
            OnCostumeTypeSelected((CostumeFilterType)index);
            UpdateCostumeToggleInteractable();

            ForceSelectEmptyIndex0();

            for (int i = 0; i < costumeToggles.Length; i++)
            {
                int idx = i;
                costumeToggles[i].onValueChanged.AddListener(isOn =>
                {
                    if (isOn)
                    {
                        preserveSelectionOnNextRefresh = false;
                        OnCostumeToggleChanged(idx);
                        OnCostumeTypeSelected((CostumeFilterType)idx);

                        ForceSelectEmptyIndex0();

                        UpdateDetailFromCurrentSelection();
                        costumeItemDotweenMove?.DORestart();
                        costumeitemDotweenFade?.DORestart();
                        UpdateCostumeToggleInteractable();
                        PlayToggleSound();
                    }
                });
            }
        }

        private int FindIndexByItemId(CostumeType type, int itemId)
        {
            for (int i = 1; i < costumeDisplays.Count; i++)
            {
                var slot = costumeDisplays[i].ItemSlot;
                if (slot?.Item is Costume c && c.CostumeType == type && c.Id == itemId)
                    return i;
            }
            return 0;
        }


    }
}
