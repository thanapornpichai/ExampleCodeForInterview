using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RievelGame
{
    public class CostumeItemData : MonoBehaviour
    {
        [SerializeField] private GameObject itemImageObject, equipObject, selectObject;
        [SerializeField] private Image itemImage, frameImage;
        [SerializeField] private TMP_Text equipText;
        [SerializeField] private Sprite[] frameSprites;
        [SerializeField] private GameObject equipIcon;

        private bool isSelected = false;
        private bool isEquipped = false;

        private ItemSlot itemSlot;
        private int index;

        public int Index => index;
        public ItemSlot ItemSlot => itemSlot;
        public bool IsEquipped => isEquipped;
        public bool IsSelected => isSelected;
        public bool HasInventory { get; private set; }

        public void SetEmptyItem(bool isSelected = false)
        {
            itemSlot = null;
            index = -1;

            SetEquipped(false);
            SetSelected(isSelected);

            frameImage.sprite = frameSprites[0];
            itemImageObject.SetActive(false);
            itemImage.sprite = null;
        }

        public void SetItem(int index, ItemSlot itemSlot, bool isEquipped = false, bool isSelected = false, bool isInInventory = true)
        {
            this.index = index;
            this.itemSlot = itemSlot;
            this.HasInventory = isInInventory;

            itemImageObject.SetActive(true);
            itemSlot.Item.SetIcon(itemImage);

            int rarityIndex = itemSlot.Item.ItemRarityIndex;
            frameImage.sprite = frameSprites[rarityIndex + 1];

            this.isEquipped = isEquipped;
            SetEquipped(isEquipped);
            SetSelected(isSelected);

            var color = isInInventory ? Color.white : new Color(0.5f, 0.5f, 0.5f, 0.8f);
            itemImage.color = color;
            frameImage.color = color;
        }

        public void SetEquipped(bool equipped)
        {
            if (itemSlot == null)
            {
                isEquipped = false;
                equipObject.SetActive(false);
                equipText.text = "";
                equipIcon.SetActive(false);
                return;
            }

            isEquipped = equipped;
            equipObject.SetActive(equipped);
            equipText.text = equipped ? "Equipped" : "";
            equipIcon.SetActive(equipped);
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            selectObject.SetActive(selected);
        }
    }
}
