using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.UI;

// Attach to a tray whose direct children include the draggable cards.
// Run before cards capture their starting positions and restore any saved moves.
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class DraggableCardShuffler : MonoBehaviour
{
    public const string RoomSeedKey = "SGH_DraggableCardSeed";

    private Dictionary<Transform, int> layoutOrder;

    public static int CreateSeed() => System.Guid.NewGuid().GetHashCode();

    private void Awake()
    {
        int seed;
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomSeedKey, out object value)
            && value is int roomSeed)
        {
            seed = roomSeed;
        }
        else if (!PhotonNetwork.InRoom || PhotonNetwork.OfflineMode)
        {
            seed = CreateSeed();
        }
        else
        {
            // Games started before the seed was introduced keep their authored layout.
            return;
        }

        var cards = new List<RectTransform>();
        var startingPositions = new List<Vector3>();
        var startingSiblingIndices = new List<int>();
        foreach (Transform child in transform)
        {
            if (child is RectTransform rect && child.TryGetComponent<DraggableCard>(out _))
            {
                cards.Add(rect);
                startingPositions.Add(rect.anchoredPosition3D);
                startingSiblingIndices.Add(child.GetSiblingIndex());
            }
        }

        if (cards.Count < 2) return;

        // The first authored card's scene view distinguishes trays in the same room.
        PhotonView firstView = cards[0].GetComponent<PhotonView>();
        var random = new System.Random(firstView != null ? seed ^ firstView.sceneViewId : seed);

        bool orderChanged = false;
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int swapIndex = random.Next(i + 1);
            if (swapIndex == i) continue;
            (cards[i], cards[swapIndex]) = (cards[swapIndex], cards[i]);
            orderChanged = true;
        }

        // A shuffle that only draws self-swaps would leave the cards in authored order.
        if (!orderChanged)
            (cards[0], cards[1]) = (cards[1], cards[0]);

        if (TryGetComponent<LayoutGroup>(out var layout) && layout.enabled)
        {
            // Layout groups overwrite card coordinates using sibling order.
            var children = new Transform[transform.childCount];
            for (int i = 0; i < children.Length; i++)
                children[i] = transform.GetChild(i);

            layoutOrder = new Dictionary<Transform, int>(cards.Count);
            for (int i = 0; i < cards.Count; i++)
            {
                children[startingSiblingIndices[i]] = cards[i];
                layoutOrder.Add(cards[i], i);
            }

            for (int i = 0; i < children.Length; i++)
                children[i].SetSiblingIndex(i);
            return;
        }

        for (int i = 0; i < cards.Count; i++)
            cards[i].anchoredPosition3D = startingPositions[i];
    }

    internal void RestoreLayoutOrder(Transform card)
    {
        if (layoutOrder == null || !layoutOrder.TryGetValue(card, out int rank)) return;

        // Returning cards are appended by SetParent. Insert before the first card
        // ranked after this one, even when other cards are still in answer slots.
        int currentIndex = card.GetSiblingIndex();
        for (int i = 0; i < currentIndex; i++)
        {
            if (layoutOrder.TryGetValue(transform.GetChild(i), out int siblingRank) && siblingRank > rank)
            {
                card.SetSiblingIndex(i);
                return;
            }
        }
    }
}
