using System.Collections.Generic;
using UnityEngine;
using CrazyElevator.Managers;
using CrazyElevator.Shared;

namespace CrazyElevator.Match
{
    using Game = CrazyElevator.Managers.ElevatorManager;

    // Shaft items: something to race for in every round, not only hazard rounds.
    // Every 6-9 s during a live 1v1 round a Coin (+25), Turbo (4 s boost) or Oil
    // slick (spin-out, floor rails only) appears on a floor rail or in a centre
    // lane. The first car to touch it takes it. At most three at a time; each
    // lasts 14 s and blinks before it vanishes. Tutorial practice has none.
    public sealed partial class ElevatorMatch
    {
        enum ShaftItemKind { Coin, Turbo, Oil }

        sealed class ShaftItem
        {
            public ShaftItemKind Kind;
            public Vector2 Position;   // route space: x, and y = height in the shaft
            public Transform View;
            public float Life;
        }

        const int MaxShaftItems = 3;
        const float ShaftItemLife = 14f;
        const float ShaftItemReach = 2.6f;
        const int CoinPoints = 25;
        readonly List<ShaftItem> shaftItems = new List<ShaftItem>();
        float shaftItemClock = 5f;
        float vipSparkleClock;

        bool ShaftItemsLive => Running && SharedShaftView && !Finished && !Paused && !MenuManager.TutorialActive
            && !dimensionRevealActive && !MenuManager.RoundPassengerIntroductionActive
            && !player.CountdownPlaying && !Rival.CountdownPlaying && !player.ShiftFinished;

        void TickShaftItems(float dt)
        {
            if (!ShaftItemsLive)
            {
                if (Finished || MenuManager.TutorialActive) ClearShaftItems();
                return;
            }
            // The waiting VIP glitters gold so it reads from anywhere on screen.
            vipSparkleClock -= dt;
            if (vipSparkleClock <= 0f)
            {
                vipSparkleClock = .12f;
                foreach (CrazyElevator.Shared.Rider rider in player.MatchRound.DuelPickups)
                    if (rider.IsVip && !rider.Boarded && !rider.Resolved
                        && player.TryGetWaitingPassengerWorldPosition(rider, out Vector3 vipWorld))
                        player.SparkleAt(vipWorld + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(1f, 8f), -1f),
                            new Color32(255, 214, 72, 255));
            }
            shaftItemClock -= dt;
            if (shaftItemClock <= 0f)
            {
                shaftItemClock = Random.Range(6f, 9f);
                if (shaftItems.Count < MaxShaftItems) SpawnShaftItem();
            }
            float time = Time.time;
            for (int i = shaftItems.Count - 1; i >= 0; i--)
            {
                ShaftItem item = shaftItems[i];
                item.Life -= dt;
                // Robo's magnet pulls coins and turbos toward its car (never oil).
                if (item.Kind != ShaftItemKind.Oil)
                    foreach (Game car in new[] { player, Rival })
                        if (car != null && car.HasItemMagnet
                            && (car.ShaftRoutePosition - item.Position).sqrMagnitude < 18f * 18f)
                            item.Position = Vector2.MoveTowards(item.Position, car.ShaftRoutePosition, 14f * dt);
                Game taker = TouchingCar(item);
                if (taker != null)
                {
                    ApplyShaftItem(item, taker);
                    RemoveShaftItem(i);
                    continue;
                }
                if (item.Life <= 0f) { RemoveShaftItem(i); continue; }
                if (item.View == null) continue;
                // Bob and spin; blink in the last two seconds.
                Transform world = player.ShaftWorldRoot;
                float bob = item.Kind == ShaftItemKind.Oil ? 0f : Mathf.Sin(time * 3f + i) * .3f;
                item.View.localPosition = new Vector3(item.Position.x, item.Position.y + bob, -1.6f);
                if (item.Kind != ShaftItemKind.Oil) item.View.localRotation = Quaternion.Euler(0f, time * 140f, 0f);
                bool visible = item.Life > 2f || Mathf.Repeat(item.Life * 6f, 1f) > .35f;
                if (item.View.gameObject.activeSelf != visible) item.View.gameObject.SetActive(visible);
            }
        }

        Game TouchingCar(ShaftItem item)
        {
            foreach (Game car in new[] { player, Rival })
            {
                if (car == null || !car.MovingInShaft) continue;
                if ((car.ShaftRoutePosition - item.Position).sqrMagnitude <= ShaftItemReach * ShaftItemReach) return car;
            }
            return null;
        }

        void ApplyShaftItem(ShaftItem item, Game car)
        {
            switch (item.Kind)
            {
                case ShaftItemKind.Coin: car.CollectCoinItem(CoinPoints); break;
                case ShaftItemKind.Turbo: car.CollectTurboItem(); break;
                case ShaftItemKind.Oil: car.HitOilItem(); break;
            }
        }

        void SpawnShaftItem()
        {
            Transform world = player.ShaftWorldRoot;
            if (world == null) return;
            float roll = Random.value;
            ShaftItemKind kind = roll < .45f ? ShaftItemKind.Coin : roll < .75f ? ShaftItemKind.Turbo : ShaftItemKind.Oil;
            int minFloor = player.ActiveMinFloor, maxFloor = player.ActiveMaxFloor;
            Vector2 position = default;
            bool placed = false;
            for (int attempt = 0; attempt < 8 && !placed; attempt++)
            {
                int floor = Random.Range(minFloor, maxFloor + 1);
                // Oil sits on floor rails; coins and turbos also float in a centre lane between floors.
                bool rail = kind == ShaftItemKind.Oil || floor >= maxFloor || Random.value < .5f;
                if (rail)
                {
                    float[] spots = { -14f, -6.5f, 6.5f, 14f };
                    position = new Vector2(ShaftCenterX + spots[Random.Range(0, spots.Length)],
                        floor * Game.ShaftFloorHeight + (kind == ShaftItemKind.Oil ? .35f : 1.4f));
                }
                else
                    position = new Vector2(ShaftX(Random.Range(0, 2)), (floor + .5f) * Game.ShaftFloorHeight + 1.4f);
                placed = true;
                foreach (ShaftItem other in shaftItems)
                    if ((other.Position - position).sqrMagnitude < 16f) placed = false;
                foreach (Game car in new[] { player, Rival })
                    if ((car.ShaftRoutePosition - position).sqrMagnitude < 36f) placed = false;
            }
            if (!placed) return;
            var item = new ShaftItem { Kind = kind, Position = position, Life = ShaftItemLife };
            item.View = BuildShaftItemView(kind, world);
            item.View.localPosition = new Vector3(position.x, position.y, -1.6f);
            shaftItems.Add(item);
            SfxManager.Instance?.PlayPop(.25f);
        }

        Transform BuildShaftItemView(ShaftItemKind kind, Transform world)
        {
            var root = new GameObject("Shaft item " + kind).transform;
            root.gameObject.layer = 31;
            root.SetParent(world, false);
            Color gold = new Color32(255, 205, 64, 255);
            switch (kind)
            {
                case ShaftItemKind.Coin:
                    player.CreateShaftProp("Coin", PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.7f, .16f, 1.7f), gold, root, new Vector3(90f, 0f, 0f));
                    player.CreateShaftProp("Coin face", PrimitiveType.Cylinder, Vector3.back * .05f, new Vector3(1.05f, .18f, 1.05f),
                        new Color32(255, 236, 150, 255), root, new Vector3(90f, 0f, 0f));
                    break;
                case ShaftItemKind.Turbo:
                    player.CreateShaftProp("Turbo can", PrimitiveType.Capsule, Vector3.zero, new Vector3(.95f, .75f, .95f), new Color32(255, 128, 52, 255), root);
                    player.CreateShaftProp("Turbo stripe", PrimitiveType.Cylinder, Vector3.zero, new Vector3(1f, .12f, 1f), new Color32(255, 246, 228, 255), root);
                    player.CreateShaftProp("Turbo bolt", PrimitiveType.Cube, Vector3.back * .5f, new Vector3(.28f, .8f, .1f), gold, root, new Vector3(0f, 0f, 20f));
                    break;
                case ShaftItemKind.Oil:
                    player.CreateShaftProp("Oil puddle", PrimitiveType.Sphere, Vector3.zero, new Vector3(2.8f, .22f, 1.5f), new Color32(32, 28, 44, 255), root);
                    player.CreateShaftProp("Oil sheen", PrimitiveType.Sphere, new Vector3(-.4f, .08f, -.2f), new Vector3(.9f, .1f, .45f), new Color32(110, 90, 170, 255), root);
                    player.CreateShaftProp("Oil drop", PrimitiveType.Sphere, new Vector3(1.4f, .05f, .2f), new Vector3(.5f, .12f, .35f), new Color32(32, 28, 44, 255), root);
                    break;
            }
            return root;
        }

        void RemoveShaftItem(int index)
        {
            if (shaftItems[index].View != null) Destroy(shaftItems[index].View.gameObject);
            shaftItems.RemoveAt(index);
        }

        void ClearShaftItems()
        {
            for (int i = shaftItems.Count - 1; i >= 0; i--) RemoveShaftItem(i);
            shaftItemClock = 5f;
        }

        // Small labels so every item reads at a glance.
        void DrawShaftItemLabels(Camera camera, Rect view, float scale)
        {
            if (Event.current.type != EventType.Repaint) return;
            Transform world = player.ShaftWorldRoot;
            if (world == null) return;
            foreach (ShaftItem item in shaftItems)
            {
                if (item.View == null || !item.View.gameObject.activeSelf) continue;
                Vector3 top = world.TransformPoint(new Vector3(item.Position.x, item.Position.y + 1.9f, -1.6f));
                if (!TryProjectMapPoint(camera, view, top, out Vector2 point)) continue;
                string text = item.Kind == ShaftItemKind.Coin ? "+" + CoinPoints : item.Kind == ShaftItemKind.Turbo ? "TURBO" : "OIL!";
                Color accent = item.Kind == ShaftItemKind.Coin ? Gold : item.Kind == ShaftItemKind.Turbo
                    ? new Color32(255, 150, 60, 255) : new Color32(150, 130, 200, 255);
                Vector2 size = new Vector2(item.Kind == ShaftItemKind.Coin ? 42f : 58f, 20f) * scale;
                Rect tag = new Rect(point - size * .5f, size);
                tag.x = Mathf.Clamp(tag.x, view.xMin, view.xMax - tag.width);
                MenuPresentation.Card(tag, accent, false, 2f * scale);
                var style = new GUIStyle(roundStatus) { fontSize = Mathf.Max(1, Mathf.RoundToInt(12f * scale)) };
                MenuPresentation.Label(tag, new GUIContent(text), style, MenuPresentation.Ink);
            }
        }
    }
}
