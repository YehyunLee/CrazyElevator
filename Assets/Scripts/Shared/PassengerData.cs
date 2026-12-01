using UnityEngine;

namespace CrazyElevator.Shared
{
    // Restricts a themed passenger to floors in one world; Any keeps a type universal.
    public enum PassengerTheme { Any, Office, Candy, Underwater, Forest, Space }

    // Optional unique passenger traits. Custom logic lives where it fits cleanly
    // (boarding, scoring, impairment, speech) and checks these flags.
    [System.Flags]
    public enum PassengerFeature
    {
        None = 0,
        SlowArrival = 1 << 0,
        MultiSpace = 1 << 2,
        UrgencySpeech = 1 << 3,
        ClearsRust = 1 << 4,
        GroupParty = 1 << 5,
        SpeedBoost = 1 << 6,
        SpeedSlow = 1 << 7,
        CryingBaby = 1 << 8,
        CalmsBaby = 1 << 9,
        StunsMonster = 1 << 10,
        BlocksTornado = 1 << 11,
        StrongCollision = 1 << 12,
        ForestScout = 1 << 13,
        ForestShortcut = 1 << 14,
        ForestSporeGuard = 1 << 15,
        GravityAnchor = 1 << 16,
        UfoLink = 1 << 17,
        // Rival tricks: a happy delivery hits the other elevator in 1v1.
        InkSplat = 1 << 18,
        Pickpocket = 1 << 19,
        StarStrike = 1 << 20,
        // Passengers that interact with other passengers or the other car.
        CoffeeBreak = 1 << 21,
        BubbleGun = 1 << 22,
        LoveArrow = 1 << 23,
        ItemMagnet = 1 << 24,
        FanClub = 1 << 25
    }
}

namespace CrazyElevator.Shared
{
    // Shared designer-facing passenger template. Prefabs keep visuals;
    // this asset owns the rules data Liam's diagram called PassengerData.
    [CreateAssetMenu(menuName = "Crazy Elevator/Passenger Data", fileName = "PassengerData")]
    public sealed class PassengerData : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Rider";
        public string kind = "GENERIC";
        public string badge = "?";
        [TextArea] public string request = "Take me somewhere.";
        [Range(0, 7)] public int colorIndex;
        [Tooltip("Any passengers can wait in every world. Choose a world for themed passengers.")]
        public PassengerTheme theme = PassengerTheme.Any;

        [Header("Rules")]
        [Range(1, 3)] public int space = 1;
        [Min(5f)] public float patience = 60f;
        public float arrivalDelay;
        public int bonus;
        public PassengerFeature features = PassengerFeature.None;

        [Header("Prefab")]
        public PassengerView prefab;

        public bool Has(PassengerFeature feature) => (features & feature) != 0;

        public bool CanWaitAt(int floor)
        {
            if (floor < 0 || floor >= ElevatorRound.Floors) return false;
            // Grandma appears on alternating underwater floors.
            if (kind == "ELDERLY" && ThemeAtFloor(floor) == PassengerTheme.Underwater
                && (floor - ElevatorRound.FloorsPerDimension * 2) % 2 != 0) return false;
            return theme == PassengerTheme.Any || theme == ThemeAtFloor(floor);
        }

        public static PassengerTheme ThemeAtFloor(int floor)
        {
            int bandSize = Mathf.Max(1, ElevatorRound.Floors / ElevatorRound.Dimensions);
            int dimension = floor / bandSize;
            return dimension == 0 ? PassengerTheme.Office : dimension == 1 ? PassengerTheme.Candy
                : dimension == 2 ? PassengerTheme.Underwater : dimension == 3 ? PassengerTheme.Forest
                : PassengerTheme.Space;
        }

        public Rider CreateRider(int origin, int destination)
        {
            return new Rider
            {
                Name = displayName,
                Kind = kind,
                Request = request,
                Badge = badge,
                Color = colorIndex,
                Origin = origin,
                Destination = destination,
                Space = Mathf.Clamp(space, 1, 3),
                Patience = patience,
                Remaining = patience,
                Arrival = arrivalDelay,
                Bonus = bonus,
                Data = this
            };
        }
    }
}

namespace CrazyElevator.Shared
{
    // Optional catalog of passenger types for designer-driven rounds.
    [CreateAssetMenu(menuName = "Crazy Elevator/Passenger Catalog", fileName = "PassengerCatalog")]
    public sealed class PassengerCatalog : ScriptableObject
    {
        public PassengerData[] types = System.Array.Empty<PassengerData>();

        public PassengerData FindKind(string kind)
        {
            if (string.IsNullOrEmpty(kind) || types == null) return null;
            foreach (var type in types)
                if (type != null && type.kind == kind) return type;
            return null;
        }
    }
}
