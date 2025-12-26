using System.Collections.Generic;
using System.Threading.Tasks;
using RievelGame;
using RievelGame.Models;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace RievelGame
{
    public class CostumeManager : MonoBehaviour
    {
        public static CostumeManager Instance { get; private set; }

        public CostumeSetting costumeSetting;

        [Header("Spawn")]
        public Transform spawnParent;

        [Header("Weapon Bone")]
        [SerializeField]
        private string[] weaponRightBones = new[]
        {
            "DEF-handle_weapon.R",
            "root",
            "DEF-handle weapon .R (Up-Down)"
        };

        [SerializeField]
        private string[] weaponLeftBones = new[]
        {
            "DEF-handle_weapon.L",
            "DEF-handleweapon.L"
        };

        private readonly Dictionary<CostumeType, GameObject> equippedCostumes = new();
        private readonly Dictionary<CostumeType, string> equippedKeys = new();

        private readonly Dictionary<string, GameObject> _prefabCache = new();

        private bool _isInitializing;

        private GameObject _outfitInstance;
        private GameObject _weaponR;
        private GameObject _weaponL;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            TryAttachInitialCostume().ContinueWith(t =>
            {
                if (t.IsFaulted)
                    Debug.LogError("[Costume] Failed to attach initial costume: " + t.Exception);
            });
        }

        public async Task<GameObject> PreloadActiveOutfit()
        {
            var activeOutfit = costumeSetting.GetActiveOutfitSkin();
            var ar = costumeSetting.CharacterSkinAssets[costumeSetting.CharacterName][activeOutfit].outfitPrefab;
            return await PreloadOutfit(ar);
        }

        public async Task PrewarmCurrentSet()
        {
            await PreloadActiveOutfit();

            PrewarmCostumePiece(costumeSetting.FaceItemName, CostumeType.Face);
            PrewarmCostumePiece(costumeSetting.HeadItemName, CostumeType.Head);
            PrewarmCostumePiece(costumeSetting.BackItemName, CostumeType.Back);
            PrewarmCostumePiece(costumeSetting.SpecialItemName, CostumeType.Special);
        }

        public async Task TryAttachInitialCostume(Dictionary<CostumeType, string> snapshot = null, bool activateNow = true)
        {
            if (_isInitializing) return;
            _isInitializing = true;

            try
            {
                var parent = spawnParent != null ? spawnParent : transform;
                var pendingActivate = new List<GameObject>();

                var activeOutfit = costumeSetting.GetActiveOutfitSkin();
                if (snapshot != null &&
                    snapshot.TryGetValue(CostumeType.Outfit, out var snapOutfit) &&
                    !string.IsNullOrEmpty(snapOutfit) &&
                    System.Enum.TryParse<SkinName>(snapOutfit, true, out var parsedOutfit))
                {
                    activeOutfit = parsedOutfit;
                }

                var outfitAsset = costumeSetting
                    .CharacterSkinAssets[costumeSetting.CharacterName][activeOutfit]
                    .outfitPrefab;

                _outfitInstance = await GetOrInstantiateOutfit(outfitAsset, parent);
                if (_outfitInstance != null)
                {
                    if (!activateNow) _outfitInstance.SetActive(false);
                    pendingActivate.Add(_outfitInstance);
                }
                else
                {
                    Debug.LogWarning("[Costume] Outfit instantiate failed (null or not succeeded).");
                }

                costumeSetting.Init();

                var activeWeapon = costumeSetting.GetActiveWeaponSkin();
                if (snapshot != null &&
                    snapshot.TryGetValue(CostumeType.Weapon, out var snapWeapon) &&
                    !string.IsNullOrEmpty(snapWeapon) &&
                    System.Enum.TryParse<SkinName>(snapWeapon, true, out var parsedWeapon))
                {
                    activeWeapon = parsedWeapon;
                }

                if (!costumeSetting.CharacterSkinAssets.TryGetValue(costumeSetting.CharacterName, out var dict))
                {
                    Debug.LogError($"[Costume] CharacterSkinAssets missing for {costumeSetting.CharacterName}");
                    dict = null;
                }

                var weaponEntry = dict != null && dict.TryGetValue(activeWeapon, out var we) ? we : null;

                SafeReleaseInstance(ref _weaponR);
                SafeReleaseInstance(ref _weaponL);

                _weaponR = await InstantiateWeaponSafeControlled(
                    weaponEntry?.weaponRPrefab,
                    ResolveBone(weaponRightBones) ?? parent,
                    targetActive: activateNow,
                    onCreated: go =>
                    {
                        if (costumeSetting.CharacterName == CharacterName.Kriger)
                            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                        if (!activateNow) pendingActivate.Add(go);
                    });

                _weaponL = await InstantiateWeaponSafeControlled(
                    weaponEntry?.weaponLPrefab,
                    ResolveBone(weaponLeftBones) ?? parent,
                    targetActive: activateNow,
                    onCreated: go =>
                    {
                        if (costumeSetting.CharacterName == CharacterName.Kriger)
                            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                        if (!activateNow) pendingActivate.Add(go);
                    });

                await Task.Yield();

                var tasks = new List<Task<GameObject>>();

                void AddAttachIfAny(CostumeType t, string committed)
                {
                    string use = null;

                    if (snapshot != null && snapshot.TryGetValue(t, out var snap))
                        use = snap;
                    else
                        use = committed;

                    if (!string.IsNullOrEmpty(use))
                        tasks.Add(AttachCostume(use, t, activateNow));
                }

                AddAttachIfAny(CostumeType.Face, costumeSetting.FaceItemName);
                AddAttachIfAny(CostumeType.Head, costumeSetting.HeadItemName);
                AddAttachIfAny(CostumeType.Back, costumeSetting.BackItemName);
                AddAttachIfAny(CostumeType.Special, costumeSetting.SpecialItemName);

                var results = await Task.WhenAll(tasks);
                foreach (var inst in results)
                    if (inst != null && !activateNow) pendingActivate.Add(inst);

                if (!activateNow)
                {
                    foreach (var go in pendingActivate)
                        if (go != null) go.SetActive(true);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
                throw;
            }
            finally
            {
                _isInitializing = false;
            }
        }

        private static bool IsRuntimeKeyValid(AssetReferenceGameObject ar)
        {
            return ar != null && ar.RuntimeKeyIsValid();
        }

        private string GetAssetKey(AssetReferenceGameObject ar)
        {
            if (ar == null) return null;
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(ar.AssetGUID)) return ar.AssetGUID;
#endif
            return ar.RuntimeKey.ToString();
        }

        private async Task<GameObject> PreloadOutfit(AssetReferenceGameObject ar)
        {
            if (!IsRuntimeKeyValid(ar)) return null;

            var key = GetAssetKey(ar);
            if (string.IsNullOrEmpty(key)) return null;

            if (_prefabCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            try
            {
                var handle = ar.LoadAssetAsync();
                var prefab = await handle.Task;

                if (handle.Status == AsyncOperationStatus.Succeeded && prefab != null)
                {
                    _prefabCache[key] = prefab;
                    return prefab;
                }

                Debug.LogWarning("[Costume] Preload outfit asset failed (Status not succeeded).");
                return null;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Costume] Preload outfit exception: {ex}");
                return null;
            }
        }

        private async Task<GameObject> GetOrInstantiateOutfit(AssetReferenceGameObject ar, Transform parent)
        {
            if (!IsRuntimeKeyValid(ar))
            {
                Debug.LogWarning("[Costume] Outfit prefab is null or RuntimeKey invalid.");
                return null;
            }

            var key = GetAssetKey(ar);
            if (!string.IsNullOrEmpty(key) && _prefabCache.TryGetValue(key, out var prefabAsset) && prefabAsset != null)
            {
                var inst = Instantiate(prefabAsset, parent, false);
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                return inst;
            }

            try
            {
                var op = ar.InstantiateAsync(parent);
                var outfitInstance = await op.Task;

                if (op.Status == AsyncOperationStatus.Succeeded && outfitInstance != null)
                {
                    return outfitInstance;
                }

                Debug.LogWarning("[Costume] Outfit instantiate failed (Status not succeeded).");
                return null;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Costume] Outfit instantiate exception: {ex}");
                return null;
            }
        }

        private async Task<GameObject> InstantiateWeaponSafeControlled(
            AssetReferenceGameObject assetRef,
            Transform finalParent,
            bool targetActive,
            System.Action<GameObject> onCreated = null)
        {
            if (assetRef == null || !assetRef.RuntimeKeyIsValid()) return null;

            GameObject go = null;
            try
            {
                var op = assetRef.InstantiateAsync(finalParent);
                go = await op.Task;

                if (op.Status != AsyncOperationStatus.Succeeded || go == null)
                {
                    Debug.LogWarning("[Costume] Weapon instantiate failed (Status not succeeded).");
                    return null;
                }

                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;

                go.SetActive(targetActive);

                onCreated?.Invoke(go);
                return go;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Costume] InstantiateWeaponSafeControlled exception: {ex}");
                return null;
            }
        }

        public async Task<GameObject> AttachCostume(string shortName, CostumeType type, bool activateNow = true)
        {
            if (string.IsNullOrEmpty(shortName))
            {
                Debug.LogWarning($"[Costume] Skip loading {type} because shortName is null or empty.");
                return null;
            }

            if (type == CostumeType.Weapon)
                return await ChangeWeapon(activateNow);

            string costumeAddress = ExtractAddressKey(shortName, type);
            string boneName = GetBoneNameForCostumeType(type);
            Transform bone = costumeSetting.FindBone(boneName);
            var parent = bone != null ? bone : (spawnParent != null ? spawnParent : transform);

            GameObject prefab;
            if (!_prefabCache.TryGetValue(costumeAddress, out prefab) || prefab == null)
            {
                var handle = Addressables.LoadAssetAsync<GameObject>(costumeAddress);
                await handle.Task;

                if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
                {
                    Debug.LogWarning($"[Costume] Failed to load Addressable: {costumeAddress}");
                    return null;
                }

                prefab = handle.Result;
                _prefabCache[costumeAddress] = prefab;
            }

            DetachCostume(type);

            GameObject instance = Instantiate(prefab, parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            equippedCostumes[type] = instance;
            equippedKeys[type] = shortName;

            if (!activateNow) instance.SetActive(false);
            return instance;
        }

        private async void PrewarmCostumePiece(string shortName, CostumeType type)
        {
            if (string.IsNullOrEmpty(shortName)) return;
            if (type == CostumeType.Weapon) return;

            var address = ExtractAddressKey(shortName, type);
            if (_prefabCache.ContainsKey(address)) return;

            var handle = Addressables.LoadAssetAsync<GameObject>(address);
            await handle.Task;
            if (handle.Status == AsyncOperationStatus.Succeeded && handle.Result != null)
            {
                _prefabCache[address] = handle.Result;
            }
        }

        public void AttachCostume(Costume costume)
        {
            if (costume == null) return;
            _ = AttachCostume(costume.Name, costume.CostumeType);
        }

        public void DetachCostume(CostumeType type)
        {
            if (equippedCostumes.TryGetValue(type, out var instance) && instance != null)
                Destroy(instance);

            equippedCostumes.Remove(type);
            equippedKeys.Remove(type);
        }

        public void DetachAll()
        {
            foreach (var type in new List<CostumeType>(equippedCostumes.Keys))
                DetachCostume(type);

            SafeReleaseInstance(ref _weaponR);
            SafeReleaseInstance(ref _weaponL);
        }

        public async Task<GameObject> ChangeWeapon(bool? forceActive = null)
        {
            if (!costumeSetting.CharacterSkinAssets.TryGetValue(costumeSetting.CharacterName, out var dict))
            {
                Debug.LogError($"[Costume] CharacterSkinAssets missing for {costumeSetting.CharacterName}");
                return null;
            }

            bool targetActive = forceActive ?? true;

            var activeWeapon = costumeSetting.GetActiveWeaponSkin();
            if (!dict.TryGetValue(activeWeapon, out var weaponEntry))
            {
                Debug.LogWarning($"[Costume] Weapon '{costumeSetting.WeaponItemName}' not found for {costumeSetting.CharacterName}");
                return null;
            }

            SafeReleaseInstance(ref _weaponR);
            SafeReleaseInstance(ref _weaponL);

            var parentDefault = spawnParent != null ? spawnParent : transform;

            _weaponR = await InstantiateWeaponSafeControlled(
                weaponEntry?.weaponRPrefab,
                ResolveBone(weaponRightBones) ?? parentDefault,
                targetActive,
                go =>
                {
                    if (costumeSetting.CharacterName == CharacterName.Kriger)
                        go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                });

            _weaponL = await InstantiateWeaponSafeControlled(
                weaponEntry?.weaponLPrefab,
                ResolveBone(weaponLeftBones) ?? parentDefault,
                targetActive,
                go =>
                {
                    if (costumeSetting.CharacterName == CharacterName.Kriger)
                        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                });

            return _weaponR != null ? _weaponR : _weaponL;
        }

        public string GetEquippedKey(CostumeType type) =>
            equippedKeys.TryGetValue(type, out var key) ? key : null;

        public Dictionary<CostumeType, string> GetAllEquippedKeys() =>
            new(equippedKeys);

        public GameObject GetEquippedObject(CostumeType type) =>
            equippedCostumes.TryGetValue(type, out var obj) ? obj : null;

        public async void OnClickTryAttachInitialCostume()
        {
            if (_isInitializing) return;

            ClearExistingCharacter();

            try
            {
                await TryAttachInitialCostume();
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }

            costumeSetting.RefreshCapeReference();
        }

        public async void RebuildBaseWithSnapshot(Dictionary<CostumeType, string> snapshot)
        {
            if (_isInitializing) return;

            ClearExistingCharacter();
            try
            {
                await TryAttachInitialCostume(snapshot, activateNow: true);
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
            }

            costumeSetting.RefreshCapeReference();
        }

        public async void EnsureBaseBuilt()
        {
            if (_isInitializing) return;
            if (_outfitInstance != null) return;

            await TryAttachInitialCostume();
        }

        private void OnDestroy()
        {
            DetachAll();
            SafeReleaseInstance(ref _outfitInstance);
        }

        private void ClearExistingCharacter()
        {
            var parent = spawnParent != null ? spawnParent : transform;

            DetachAll();

            SafeReleaseInstance(ref _outfitInstance);
            _outfitInstance = null;

            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child != null) Destroy(child.gameObject);
            }
        }

        private static void SafeReleaseInstance(ref GameObject go)
        {
            if (go == null) return;

            try
            {
                Addressables.ReleaseInstance(go);
            }
            catch
            {
                if (go != null) Object.Destroy(go);
            }

            go = null;
        }

        private Transform ResolveBone(IEnumerable<string> candidateNames)
        {
            if (candidateNames == null) return null;

            foreach (var name in candidateNames)
            {
                if (string.IsNullOrEmpty(name)) continue;

                var bone = costumeSetting.FindBone(name);
                if (bone != null) return bone;
            }

            return null;
        }

        private string GetBoneNameForCostumeType(CostumeType type)
        {
            return type switch
            {
                CostumeType.Head => "Acc_Bone",
                CostumeType.Face => "Acc_Bone",
                CostumeType.Back => "DEF-spine.002",
                CostumeType.Weapon => "DEF-handle_weapon.R",
                CostumeType.Special => "Foot_L",
                _ => "Hips"
            };
        }

        private string ExtractAddressKey(string shortOrFull, CostumeType type)
        {
            if (string.IsNullOrEmpty(shortOrFull))
                return null;

            if (shortOrFull.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase) ||
                shortOrFull.Contains("/Character/Costumes/"))
            {
                return shortOrFull;
            }

            string folder = type.ToString();
            return $"Assets/Addressables/Character/Costumes/{folder}/{shortOrFull}.prefab";
        }

        public void ReapplyAllEquippedCostumes()
        {
            foreach (var kvp in equippedKeys)
                _ = AttachCostume(kvp.Value, kvp.Key);
        }

        public void SetWeaponActive(bool active)
        {
            if (_weaponR != null) _weaponR.SetActive(active);
            if (_weaponL != null) _weaponL.SetActive(active);
        }

        public void SetWeaponRActive(bool active)
        {
            if (_weaponR != null) _weaponR.SetActive(active);
        }

        public void SetWeaponLActive(bool active)
        {
            if (_weaponL != null) _weaponL.SetActive(active);
        }
    }
}
