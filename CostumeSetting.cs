using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace RievelGame
{
    public class CostumeSetting : MonoBehaviour
    {
        public Transform rootBone;
        private Dictionary<string, Transform> boneMap;
        [SerializeField] private CharacterName characterName;

        [SerializeField] private string faceItemName;
        [SerializeField] private string headItemName;
        [SerializeField] private SkinName outfitItemName;
        [SerializeField] private string backItemName;
        [SerializeField] private string specialItemName;
        [SerializeField] private SkinName weaponItemName;

        [Header("Preview (String types)")]
        [SerializeField] private string previewFaceItemName;
        [SerializeField] private string previewHeadItemName;
        [SerializeField] private string previewBackItemName;
        [SerializeField] private string previewSpecialItemName;

        [SerializeField] private bool hasPreviewFace;
        [SerializeField] private bool hasPreviewHead;
        [SerializeField] private bool hasPreviewBack;
        [SerializeField] private bool hasPreviewSpecial;

        [Header("Preview (Skin types)")]
        [SerializeField] private SkinName previewOutfitItemName;
        [SerializeField] private SkinName previewWeaponItemName;
        [SerializeField] private bool hasPreviewOutfit;
        [SerializeField] private bool hasPreviewWeapon;

        [Header("Cape")]
        [SerializeField] GameObject characterCape;
        [SerializeField] private Character[] characters;

        [Header("Auto-detect Cape")]
        [SerializeField] private string[] capeNameKeywords = { "Cape" };
        [SerializeField] private bool autoDetectCapeOnStart = true;

        public Dictionary<CharacterName, Dictionary<SkinName, CharacterSkin>> CharacterSkinAssets;

        public CharacterName CharacterName { get => characterName; set => characterName = value; }
        public string FaceItemName { get => faceItemName; set => faceItemName = value; }
        public string HeadItemName { get => headItemName; set => headItemName = value; }
        public SkinName OutfitItemName { get => outfitItemName; set => outfitItemName = value; }
        public string BackItemName { get => backItemName; set => backItemName = value; }
        public string SpecialItemName { get => specialItemName; set => specialItemName = value; }
        public SkinName WeaponItemName { get => weaponItemName; set => weaponItemName = value; }

        public string GetActiveFace() => hasPreviewFace ? previewFaceItemName : faceItemName;
        public string GetActiveHead() => hasPreviewHead ? previewHeadItemName : headItemName;
        public string GetActiveBack() => hasPreviewBack ? previewBackItemName : backItemName;
        public string GetActiveSpecial() => hasPreviewSpecial ? previewSpecialItemName : specialItemName;

        public SkinName GetActiveOutfitSkin() => hasPreviewOutfit ? previewOutfitItemName : outfitItemName;
        public SkinName GetActiveWeaponSkin() => hasPreviewWeapon ? previewWeaponItemName : weaponItemName;

        private void Awake()
        {
            if (GameInfo.DEBUG_MODE)
                GameData.Player.SetCharacterRole(CharacterRole.Mage);

            Init();
            foreach (var character in characters)
            {
                CharacterSkinAssets ??= new Dictionary<CharacterName, Dictionary<SkinName, CharacterSkin>>();
                var skinDict = new Dictionary<SkinName, CharacterSkin>();
                foreach (var skin in character.skins)
                    skinDict[skin.name] = skin;
                CharacterSkinAssets[character.name] = skinDict;
            }

            ResetPreviewFromCommittedAll();
        }

        private void Start()
        {
            if (GameData.Player == null || GameData.Player.Character == null)
                Debug.Log("Character data GameData.Player.Character not ready");

            Debug.Log($"CostumeSetting Start: {characterName}, {outfitItemName}, {weaponItemName}");

            if (autoDetectCapeOnStart) RefreshCapeReference();
        }

        public void Init()
        {
            if (rootBone == null)
            {
                boneMap = null;
                return;
            }

            boneMap = new Dictionary<string, Transform>();
            foreach (var t in rootBone.GetComponentsInChildren<Transform>(true))
                if (!boneMap.ContainsKey(t.name))
                    boneMap[t.name] = t;
        }

        public void BindRoot(Transform newRoot)
        {
            rootBone = newRoot;
            Init();
        }

        public Transform FindBone(params string[] boneNames)
        {
            if (boneMap == null) Init();
            if (boneMap == null || boneNames == null) return null;

            foreach (var name in boneNames)
                if (!string.IsNullOrEmpty(name) && boneMap.TryGetValue(name, out var bone))
                    return bone;

            return null;
        }

        public void SetEquippedCostumeName(CostumeType type, string itemName)
        {
            switch (type)
            {
                case CostumeType.Face: faceItemName = itemName; break;
                case CostumeType.Head: headItemName = itemName; break;
                case CostumeType.Back: backItemName = itemName; break;
                case CostumeType.Special: specialItemName = itemName; break;

                case CostumeType.Outfit:
                    outfitItemName = Enum.TryParse(itemName, out SkinName skin) ? skin : default;
                    break;

                case CostumeType.Weapon:
                    weaponItemName = Enum.TryParse(itemName, out SkinName weaponSkin) ? weaponSkin : default;
                    break;
            }
        }

        public void SetEmptyCostume(CostumeType type)
        {
            switch (type)
            {
                case CostumeType.Face: faceItemName = null; break;
                case CostumeType.Head: headItemName = null; break;
                case CostumeType.Outfit: outfitItemName = default; break;
                case CostumeType.Back: backItemName = null; break;
                case CostumeType.Special: specialItemName = null; break;
                case CostumeType.Weapon: weaponItemName = default; break;
            }
        }

        public void SetEmptyCostumeAll()
        {
            faceItemName = headItemName = backItemName = specialItemName = null;
            outfitItemName = weaponItemName = default;
        }

        public string GetEquippedCostumeName(CostumeType type) => type switch
        {
            CostumeType.Face => faceItemName,
            CostumeType.Head => headItemName,
            CostumeType.Outfit => outfitItemName.ToString(),
            CostumeType.Back => backItemName,
            CostumeType.Special => specialItemName,
            CostumeType.Weapon => weaponItemName.ToString(),
            _ => null
        };

        // ---------- Cape ----------
        public bool RefreshCapeReference()
        {
            if (rootBone == null)
            {
                Debug.LogWarning("rootBone is null, cannot search cape.");
                return false;
            }

            Transform top = rootBone;
            while (top.parent != null) top = top.parent;

            Transform best = FindCapeTransform(top, capeNameKeywords);
            if (best != null)
            {
                characterCape = best.gameObject;
                return true;
            }

            Debug.Log("Cape not found under character hierarchy.");
            characterCape = null;
            return false;
        }

        public void SetCapeActive(bool active)
        {
            if (characterCape != null)
                characterCape.SetActive(active);
        }

        private Transform FindCapeTransform(Transform searchRoot, string[] keywords)
        {
            Transform best = null;
            int bestScore = int.MaxValue;

            var all = searchRoot.GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
            {
                if (t == null || string.IsNullOrEmpty(t.name)) continue;

                bool match = false;
                foreach (var k in keywords)
                    if (!string.IsNullOrEmpty(k) &&
                        t.name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                    { match = true; break; }

                if (!match) continue;

                int score = 3;
                if (t.GetComponent<Cloth>() != null) score = 0;
                else if (t.GetComponent<SkinnedMeshRenderer>() != null) score = 1;
                else if (t.GetComponent<MeshRenderer>() != null) score = 2;

                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        public void ToogleCape(bool isActive)
        {
            if (characterCape == null)
            {
                Debug.LogWarning("characterCape is null, cannot toggle cape.");
                return;
            }
            characterCape.SetActive(isActive);
        }
        // ---------- End Cape ----------

        public void SetPreviewCostumeName(CostumeType type, string itemName)
        {
            switch (type)
            {
                case CostumeType.Face:
                    previewFaceItemName = itemName;
                    hasPreviewFace = !string.IsNullOrWhiteSpace(itemName);
                    break;

                case CostumeType.Head:
                    previewHeadItemName = itemName;
                    hasPreviewHead = !string.IsNullOrWhiteSpace(itemName);
                    break;

                case CostumeType.Back:
                    previewBackItemName = itemName;
                    hasPreviewBack = !string.IsNullOrWhiteSpace(itemName);
                    break;

                case CostumeType.Special:
                    previewSpecialItemName = itemName;
                    hasPreviewSpecial = !string.IsNullOrWhiteSpace(itemName);
                    break;

                case CostumeType.Outfit:
                    if (Enum.TryParse(itemName, true, out SkinName skin))
                    {
                        previewOutfitItemName = skin;
                        hasPreviewOutfit = true;
                    }
                    else hasPreviewOutfit = false;
                    break;

                case CostumeType.Weapon:
                    if (Enum.TryParse(itemName, true, out SkinName weaponSkin))
                    {
                        previewWeaponItemName = weaponSkin;
                        hasPreviewWeapon = true;
                    }
                    else hasPreviewWeapon = false;
                    break;
            }
        }

        public void ClearPreview(CostumeType type)
        {
            switch (type)
            {
                case CostumeType.Face: hasPreviewFace = false; previewFaceItemName = null; break;
                case CostumeType.Head: hasPreviewHead = false; previewHeadItemName = null; break;
                case CostumeType.Back: hasPreviewBack = false; previewBackItemName = null; break;
                case CostumeType.Special: hasPreviewSpecial = false; previewSpecialItemName = null; break;
                case CostumeType.Outfit: hasPreviewOutfit = false; break;
                case CostumeType.Weapon: hasPreviewWeapon = false; break;
            }
        }

        public void CommitPreview(CostumeType type)
        {
            switch (type)
            {
                case CostumeType.Face:
                    if (hasPreviewFace) { faceItemName = previewFaceItemName; hasPreviewFace = false; }
                    break;

                case CostumeType.Head:
                    if (hasPreviewHead) { headItemName = previewHeadItemName; hasPreviewHead = false; }
                    break;

                case CostumeType.Back:
                    if (hasPreviewBack) { backItemName = previewBackItemName; hasPreviewBack = false; }
                    break;

                case CostumeType.Special:
                    if (hasPreviewSpecial) { specialItemName = previewSpecialItemName; hasPreviewSpecial = false; }
                    break;

                case CostumeType.Outfit:
                    if (hasPreviewOutfit) { outfitItemName = previewOutfitItemName; hasPreviewOutfit = false; }
                    break;

                case CostumeType.Weapon:
                    if (hasPreviewWeapon) { weaponItemName = previewWeaponItemName; hasPreviewWeapon = false; }
                    break;
            }
        }

        public bool HasPreview(CostumeType type) => type switch
        {
            CostumeType.Face => hasPreviewFace,
            CostumeType.Head => hasPreviewHead,
            CostumeType.Back => hasPreviewBack,
            CostumeType.Special => hasPreviewSpecial,
            CostumeType.Outfit => hasPreviewOutfit,
            CostumeType.Weapon => hasPreviewWeapon,
            _ => false
        };

        public void SetPreviewEnabled(CostumeType type, bool enabled)
        {
            switch (type)
            {
                case CostumeType.Face: hasPreviewFace = enabled && !string.IsNullOrWhiteSpace(previewFaceItemName); break;
                case CostumeType.Head: hasPreviewHead = enabled && !string.IsNullOrWhiteSpace(previewHeadItemName); break;
                case CostumeType.Back: hasPreviewBack = enabled && !string.IsNullOrWhiteSpace(previewBackItemName); break;
                case CostumeType.Special: hasPreviewSpecial = enabled && !string.IsNullOrWhiteSpace(previewSpecialItemName); break;
                case CostumeType.Outfit: hasPreviewOutfit = enabled; break;
                case CostumeType.Weapon: hasPreviewWeapon = enabled; break;
            }
        }

        public void ResetPreviewFromCommittedAll()
        {
            previewFaceItemName = faceItemName; hasPreviewFace = !string.IsNullOrWhiteSpace(previewFaceItemName);
            previewHeadItemName = headItemName; hasPreviewHead = !string.IsNullOrWhiteSpace(previewHeadItemName);
            previewBackItemName = backItemName; hasPreviewBack = !string.IsNullOrWhiteSpace(previewBackItemName);
            previewSpecialItemName = specialItemName; hasPreviewSpecial = !string.IsNullOrWhiteSpace(previewSpecialItemName);

            previewOutfitItemName = outfitItemName; hasPreviewOutfit = !EqualityComparer<SkinName>.Default.Equals(previewOutfitItemName, default);
            previewWeaponItemName = weaponItemName; hasPreviewWeapon = !EqualityComparer<SkinName>.Default.Equals(previewWeaponItemName, default);
        }

        public void RevertOutfitWeapon()
        {
            previewOutfitItemName = outfitItemName; hasPreviewOutfit = !EqualityComparer<SkinName>.Default.Equals(outfitItemName, default);
            previewWeaponItemName = weaponItemName; hasPreviewWeapon = !EqualityComparer<SkinName>.Default.Equals(weaponItemName, default);
        }

        public void DisableAllPreviewFlags()
        {
            hasPreviewFace = false;
            hasPreviewHead = false;
            hasPreviewBack = false;
            hasPreviewSpecial = false;
            hasPreviewOutfit = false;
            hasPreviewWeapon = false;
        }

        public void EnablePreviewFlagsFromCurrentValues()
        {
            hasPreviewFace = !string.IsNullOrWhiteSpace(previewFaceItemName);
            hasPreviewHead = !string.IsNullOrWhiteSpace(previewHeadItemName);
            hasPreviewBack = !string.IsNullOrWhiteSpace(previewBackItemName);
            hasPreviewSpecial = !string.IsNullOrWhiteSpace(previewSpecialItemName);

            hasPreviewOutfit = IsValidPreviewSkin(previewOutfitItemName);
            hasPreviewWeapon = IsValidPreviewSkin(previewWeaponItemName);
        }

        private bool IsValidPreviewSkin(SkinName skin)
        {
            var name = skin.ToString();
            if (string.Equals(name, "None", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        [Serializable]
        public class Character
        {
            public CharacterName name;
            public List<CharacterSkin> skins;
        }

        [Serializable]
        public class CharacterSkin
        {
            public SkinName name;
            public AssetReferenceGameObject outfitPrefab;
            public AssetReferenceGameObject weaponRPrefab;
            public AssetReferenceGameObject weaponLPrefab;
        }
    }
}
