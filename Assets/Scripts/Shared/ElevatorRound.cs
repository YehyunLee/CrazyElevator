using System;
using System.Collections.Generic;

namespace CrazyElevator.Shared
{
    public enum BoardingDoor { Left, Front, Right }

    public sealed class Rider
    {
        // Optional ScriptableObject template; Kind string remains the runtime key.
        public PassengerData Data;

        // Passenger identity and presentation.
        public string Name;
        public string Request;
        public string Kind;
        public string Badge;
        public string Status;
        public int Color;

        public bool HasFeature(PassengerFeature feature) =>
            (Data != null && Data.Has(feature)) || FeatureFallback(feature);

        bool FeatureFallback(PassengerFeature feature)
        {
            switch (feature)
            {
                case PassengerFeature.SlowArrival: return Arrival > 0 || Kind == "ELDERLY";
                case PassengerFeature.MultiSpace: return Space > 1;
                case PassengerFeature.UrgencySpeech: return Kind == "INTERVIEW";
                case PassengerFeature.ClearsRust: return Kind == "HANDYMAN";
                case PassengerFeature.GroupParty: return Kind == "GROUP" || Space >= 3;
                case PassengerFeature.SpeedBoost: return Kind == "GROUP";
                case PassengerFeature.SpeedSlow: return Kind == "ELDERLY";
                case PassengerFeature.CryingBaby: return Kind == "PREGNANT";
                case PassengerFeature.CalmsBaby: return Kind == "ELDERLY";
                case PassengerFeature.StunsMonster: return Kind == "HUNTER";
                case PassengerFeature.BlocksTornado: return Kind == "DIVER";
                case PassengerFeature.StrongCollision: return Kind == "BOUNCER";
                case PassengerFeature.ForestScout: return Kind == "FAIRY";
                case PassengerFeature.ForestShortcut: return Kind == "GOBLIN";
                case PassengerFeature.ForestSporeGuard: return Kind == "MUSHROOM";
                case PassengerFeature.GravityAnchor: return Kind == "ASTRONAUT";
                case PassengerFeature.UfoLink: return Kind == "ALIEN";
                case PassengerFeature.InkSplat: return Kind == "OCTOPUS";
                case PassengerFeature.Pickpocket: return Kind == "THIEF";
                case PassengerFeature.StarStrike: return Kind == "COMET";
                case PassengerFeature.CoffeeBreak: return Kind == "COFFEE";
                case PassengerFeature.BubbleGun: return Kind == "BUBBLER";
                case PassengerFeature.LoveArrow: return Kind == "CUPID";
                case PassengerFeature.ItemMagnet: return Kind == "ROBOT";
                case PassengerFeature.FanClub: return Kind == "POPSTAR";
                default: return false;
            }
        }

        // Route, occupied space, and existing delivery bonus.
        // A stop is where on the floor the rider waits / wants to go (ElevatorRound.CenterStop = the shafts).
        public int Origin;
        public int Destination;
        public int OriginStop = ElevatorRound.CenterStop;
        public int DestinationStop = ElevatorRound.CenterStop;
        public BoardingDoor PickupDoor = BoardingDoor.Front;
        // Captured landing position, retained when earlier passengers leave.
        public int PickupQueueSlot = -1;
        public int Space;
        public int Bonus;
        public int ContestedPickupBonus;

        // Patience and mood.
        // 2 = happy, 1 = reduced mood, 0 = unhappy.
        public int Mood = 2;
        public float Patience;
        // Patience seconds remaining.
        public float Remaining;
        // Seconds until a slow waiting rider reaches the door.
        public float Arrival;

        // A match can designate one existing visible passenger as a shared VIP.
        public bool IsVip;
        public bool Boarded;
        // A shared passenger pool still needs to know which car holds a rider.
        public int BoardedBySeat = -1;
        // Optional entry delay before a waiting rider can be shown.
        public float SpawnDelay;
        // Resolved riders cannot board or score again.
        public bool Resolved;
    }

    public enum OffboardResult { None, Happy, Late, WrongFloor }

}


namespace CrazyElevator.Shared
{
    // Pure game rules; independent of scene objects and frame rate.
    public sealed class ElevatorRound
    {
        public const int Floors = 30;
        public const int Dimensions = 5;
        // Keep the authored bands spaced six floors apart. Each round uses
        // the first four landings of its band.
        public const int FloorsPerDimension = Floors / Dimensions;
        public const int PlayableFloorsPerDimension = 4;
        // Authored floor indices stay global; every world's signs start at 1.
        public static int FloorNumber(int floor)
        {
            if (floor < 0 || floor >= Floors) throw new ArgumentOutOfRangeException(nameof(floor));
            return floor % FloorsPerDimension + 1;
        }
        public const int Capacity = 9;
        public const int MissedStopPenalty = 35;
        public const int WaitingTimeoutPenalty = 20;
        public const int PracticePassengersPerSeat = 2;
        // One visible rider at a time makes each shared pickup a race instead
        // of turning every floor into a simultaneous shopping list.
        public const int DuelPickupLimit = 1;
        public const float Duration = 90f;
        // Seconds into the shift when candy (1) and underwater (2) open.
        static readonly float[] DimensionUnlockSeconds = { 0f, 40f, 110f, 150f, 190f };
        public static float DimensionUnlockAt(int dimension)
            => DimensionUnlockSeconds[Math.Max(0, Math.Min(Dimensions - 1, dimension))];
        public const float ElderlyArrivalSeconds = 1.5f;
        public const float CryingPatienceMultiplier = 1.6f;
        public const float CalmPatienceMultiplier = .5f;
        static readonly Random DestinationRandom = new Random(CrazyElevator.Trailer.TrailerHooks.Seed);
        public List<Rider> Riders = new List<Rider>();
        public int Seat { get; private set; }
        // -1 retains the full-building rules for previews and standalone rule checks.
        public int ActiveDimension { get; private set; } = -1;
        public int MinFloor => ActiveDimension < 0 ? 0 : ActiveDimension * FloorsPerDimension;
        public int MaxFloor => ActiveDimension < 0 ? Floors - 1 : MinFloor + PlayableFloorsPerDimension - 1;
        public bool ContainsFloor(int floor) => floor >= MinFloor && floor <= MaxFloor;
        public int Floor, PeakFloor, Score, Delivered, Happy, Missed, TurnedAway;
        // Each floor has five stops, left to right. The car is parked at Stop on Floor.
        public const int Stops = 5;
        public const int CenterStop = 2;
        public int Stop = CenterStop;
        // The scene decides which stops a car can reach on each floor (floor, stop).
        public Func<int, int, bool> StopOpen;
        // The tutorial keeps every rider at the shafts.
        public bool CenterStopsOnly;
        // Office stays near the shafts; later worlds spread riders across the whole floor.
        static readonly int[][] StopWeights =
        {
            new[] { 0, 2, 3, 2, 0 },
            new[] { 1, 2, 2, 2, 1 },
            new[] { 2, 2, 1, 2, 2 },
            new[] { 1, 2, 2, 2, 1 },
            new[] { 1, 2, 2, 2, 1 }
        };
        public float PeakTime;
        public float TimeLeft = Duration;
        public float Elapsed => Duration - TimeLeft;
        public int MaxUnlockedFloor => ActiveDimension >= 0 ? MaxFloor : MaxUnlockedFloorAt(Elapsed);
        int TimeBasedPassengerOfferLimit => Elapsed < 30f ? 2
            : Elapsed < 70f ? 3
            : Elapsed < 110f ? 4 : 5;
        public int PassengerOfferLimit => OfferLimitAt(Floor);
        int OfferLimitAt(int floor) => ActiveDimension >= 0 ? 3
            : PassengerData.ThemeAtFloor(floor) == PassengerTheme.Office
                ? TimeBasedPassengerOfferLimit : Math.Min(3, TimeBasedPassengerOfferLimit);
        // The first visible group at a landing is its finite roster for this shift.
        // Both elevators share these identities, just as they share Riders.
        Dictionary<int, HashSet<Rider>> revealedQueues = new Dictionary<int, HashSet<Rider>>();
        // A duel has one small set of visible pickups shared by both cars.
        List<Rider> duelPickups;
        public IReadOnlyList<Rider> DuelPickups => duelPickups ?? (IReadOnlyList<Rider>)Array.Empty<Rider>();
        bool OwnsPassengerPoolClock = true;
        // Scene variants can opt out of the prototype's consolation points for
        // passengers whose patience has completely expired.
        public bool LateDeliveriesScore = true;
        public int Load
        {
            get
            {
                int occupiedSpaces = 0;
                foreach (var rider in Riders)
                {
                    if (Owns(rider))
                        occupiedSpaces += rider.Space;
                }
                return occupiedSpaces;
            }
        }
        // Every round lasts 90 seconds. Reaching the top or clearing all
        // waiting passengers does not end it; the final Score is the result.
        public bool Finished => TimeLeft <= 0;

        // A short office-only warm-up, then candy and underwater open as
        // match-wide interludes at 0:40 and 1:50.
        public static int MaxUnlockedFloorAt(float elapsed)
        {
            int unlockedDimensions = 1;
            for (int dimension = 1; dimension < Dimensions; dimension++)
                if (elapsed >= DimensionUnlockAt(dimension)) unlockedDimensions++;
            return Math.Min(Floors - 1, unlockedDimensions * FloorsPerDimension - 1);
        }

        // Seed the built-in roster only in the worlds that match each character.
        public ElevatorRound()
        {
            SeedDefaults();
        }

        // Prefer ScriptableObject templates when a catalog is assigned.
        public static ElevatorRound FromCatalog(PassengerCatalog catalog)
        {
            if (catalog == null || catalog.types == null || catalog.types.Length == 0)
                return new ElevatorRound();

            var round = new ElevatorRound(seedDefaults: false);
            for (int f = 0; f < Floors; f++)
            {
                foreach (var type in catalog.types)
                {
                    if (type == null || type.kind == "HANDYMAN" || !type.CanWaitAt(f)) continue;
                    round.Riders.Add(type.CreateRider(f, DestinationFor(type.kind, f)));
                }
                round.AddNewWorldRiders(f);
            }
            return round;
        }

        ElevatorRound(bool seedDefaults)
        {
            if (seedDefaults) SeedDefaults();
        }

        // Keep the authored world floors, but play and deliver only inside this
        // round's dimension. Configure a fresh roster before assigning its stops.
        public void ConfigureDimension(int dimension)
        {
            if (dimension < 0 || dimension >= Dimensions)
                throw new ArgumentOutOfRangeException(nameof(dimension));
            ActiveDimension = dimension;
            Floor = PeakFloor = MinFloor;
            Stop = CenterStop;
            PeakTime = 0f;
            TimeLeft = Duration;
            revealedQueues.Clear();
            duelPickups = null;
            Riders.RemoveAll(rider => rider == null || !ContainsFloor(rider.Origin));
            foreach (Rider rider in Riders)
                rider.Destination = MinFloor + DestinationFor(rider.Kind,
                    rider.Origin - MinFloor, MaxFloor - MinFloor);
        }

        void SeedDefaults()
        {
            for (int f = 0; f < Floors; f++)
            {
                PassengerTheme world = PassengerData.ThemeAtFloor(f);
                if (world == PassengerTheme.Forest || world == PassengerTheme.Space)
                {
                    AddNewWorldRiders(f);
                    continue;
                }
                if (world == PassengerTheme.Office)
                    Add("Remy", "COURIER", "Two spaces. Quick stop!", "BOX", f, 2, 34, 0, 0, 30);
                if (world == PassengerTheme.Candy)
                    Add("Mina & Baby", "PREGNANT", "WAAAH! Keep the baby calm.", "BABY", f, 2, 42, 0, 1, 70);
                if (world == PassengerTheme.Office)
                    Add("Jules", "INTERVIEW", "My interview starts soon!", "!", f, 1, 13, 0, 2, 120);
                if (world == PassengerTheme.Office && f % 2 == 1)
                    Add("Hunter", "HUNTER", "Stuns monsters", "STUN", f, 1, 50, 0, 2, 100);
                if (world == PassengerTheme.Candy)
                    Add("Morgan", "BOSS", "Deliver me on time for my bonus.", "B", f, 1, 30, 0, 3, 140);
                if (world == PassengerTheme.Candy
                    && (f - FloorsPerDimension) % 2 == 0)
                    Add("Bouncer", "BOUNCER", "Stronger collision", "BUMP", f, 2, 50, 0, 3, 100);
                if (world == PassengerTheme.Underwater)
                    Add("Diver", "DIVER", "Blocks tornadoes", "SHIELD", f, 1, 60, 0, 4, 100);
                if (world != PassengerTheme.Underwater
                    || (f - FloorsPerDimension * 2) % 2 == 0)
                    Add("Eli", "ELDERLY", "Please wait for me...", "SLOW", f, 1, 58, ElderlyArrivalSeconds, 4, 175);
                if (world == PassengerTheme.Candy)
                    Add("The Trio", "GROUP", "All three or none!", "3X", f, 3, 32, 0, 5, 130);
                if (world == PassengerTheme.Underwater || world == PassengerTheme.Office) AddNewWorldRiders(f);
            }
        }

        // World passengers, plus one rival trickster per newer world. A trickster's
        // happy delivery hits the other elevator in 1v1 (ElevatorManager.Rivalry.cs):
        // Inky inks it, Pip pickpockets points, Cosmo drops a star on it.
        void AddNewWorldRiders(int floor)
        {
            PassengerTheme world = PassengerData.ThemeAtFloor(floor);
            int band = floor - floor / FloorsPerDimension * FloorsPerDimension;
            // Every world has at least five passenger types (Candy's count).
            if (world == PassengerTheme.Office)
                AddNewWorldRider("Coffee Intern", "COFFEE", floor, 1);
            else if (world == PassengerTheme.Underwater)
            {
                // Alternate with the Grandma floors so each landing stays readable.
                if (band % 2 == 1) AddNewWorldRider("Inky", "OCTOPUS", floor, 2);
                AddNewWorldRider("Bubbles", "BUBBLER", floor, 0);
            }
            else if (world == PassengerTheme.Forest)
            {
                AddNewWorldRider("Fairy", "FAIRY", floor, 0);
                AddNewWorldRider("Goblin", "GOBLIN", floor, 1);
                AddNewWorldRider("Mushroom", "MUSHROOM", floor, 2);
                AddNewWorldRider("Pip", "THIEF", floor, 3);
                AddNewWorldRider("Cupid", "CUPID", floor, 4);
            }
            else if (world == PassengerTheme.Space)
            {
                AddNewWorldRider("Astronaut", "ASTRONAUT", floor, 3);
                AddNewWorldRider("Alien", "ALIEN", floor, 4);
                AddNewWorldRider("Cosmo", "COMET", floor, 5);
                AddNewWorldRider("Robo", "ROBOT", floor, 0);
                AddNewWorldRider("Popstar", "POPSTAR", floor, 1);
            }
        }

        void AddNewWorldRider(string name, string kind, int floor, int color)
        {
            if (Riders.Exists(rider => rider.Origin == floor && rider.Kind == kind)) return;
            // request, badge, patience, bonus
            var (request, badge, patience, bonus) = kind switch
            {
                "FAIRY" => ("Follow the fireflies!", "GLOW", 62f, 80),
                "GOBLIN" => ("Shortcut! Hehehe.", "CUT", 55f, 70),
                "MUSHROOM" => ("Gently... I'm full of spores.", "SPORE", 70f, 60),
                "ASTRONAUT" => ("Tether locked. Nothing knocks us loose!", "ANCHOR", 65f, 90),
                "ALIEN" => ("Beam me to my floor!", "UFO", 60f, 90),
                "OCTOPUS" => ("Let's ink the other elevator!", "INK", 55f, 60),
                "THIEF" => ("Shh... I'll pick their pocket.", "STEAL", 50f, 40),
                "COMET" => ("Watch me bonk the rival!", "STAR", 55f, 60),
                "COFFEE" => ("Coffee run! Everyone perks up.", "COFFEE", 50f, 60),
                "BUBBLER" => ("Pew pew! Bubbles for the rival!", "BUBBLE", 55f, 60),
                "CUPID" => ("Love is in the elevator!", "LOVE", 60f, 60),
                "ROBOT" => ("Beep boop. Magnet online.", "MAGNET", 60f, 70),
                "POPSTAR" => ("Everyone wants my autograph!", "FANS", 50f, 80),
                _ => ("Take me to my floor.", "", 60f, 0)
            };
            Add(name, kind, request, badge, floor, 1, patience, 0f, color, bonus);
        }

        // Store a passenger with fresh patience.
        void Add(string name, string kind, string request, string badge, int from, int space,
            float patience, float arrival, int color, int bonus)
        {
            Riders.Add(new Rider { Name = name, Kind = kind, Request = request, Origin = from,
                Destination = DestinationFor(kind, from), Space = space, Patience = patience, Remaining = patience, Arrival = arrival,
                Color = color, Badge = badge, Bonus = bonus });
        }

        // Special passengers may request any other floor in their origin world.
        // Skipping the origin prevents a zero-distance trip.
        public static int RandomDestination(int origin)
        {
            if (origin < 0 || origin >= Floors) throw new ArgumentOutOfRangeException(nameof(origin));
            int firstFloor = origin / FloorsPerDimension * FloorsPerDimension;
            return firstFloor + RandomDestination(origin - firstFloor, FloorsPerDimension - 1);
        }

        static int RandomDestination(int origin, int highestFloor)
        {
            ValidateDestinationRange(origin, highestFloor);
            int choice = DestinationRandom.Next(highestFloor);
            return choice >= origin ? choice + 1 : choice;
        }

        static void ValidateDestinationRange(int origin, int highestFloor)
        {
            if (highestFloor < 1 || highestFloor >= Floors)
                throw new ArgumentOutOfRangeException(nameof(highestFloor));
            if (origin < 0 || origin > highestFloor)
                throw new ArgumentOutOfRangeException(nameof(origin));
        }

        // The match creates one set of riders, then gives its rival round those
        // same Rider objects. Each round still owns its own floor, clock and score.
        public void SharePassengerPoolWith(ElevatorRound source, int seat)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (seat < 0) throw new ArgumentOutOfRangeException(nameof(seat));
            if (source != this)
            {
                Riders = source.Riders;
                revealedQueues = source.revealedQueues;
                duelPickups = source.duelPickups;
                OwnsPassengerPoolClock = false;
            }
            Seat = seat;
        }

        public void EnableDuelPickups() => duelPickups = new List<Rider>(DuelPickupLimit);

        public void ClearTakenDuelPickups() => duelPickups?.RemoveAll(rider => rider.Boarded || rider.Resolved);

        public bool CanOfferDuelPickup(Rider rider, int stop)
        {
            if (duelPickups == null || duelPickups.Count >= DuelPickupLimit || rider == null
                || stop < 0 || stop >= Stops || rider.Boarded || rider.Resolved || rider.SpawnDelay > 0
                || !ContainsFloor(rider.Origin) || !ContainsFloor(rider.Destination)
                || !StopIsOpen(rider.Origin, stop)) return false;
            return !duelPickups.Exists(waiting => waiting.Origin == rider.Origin);
        }

        public bool TryOfferDuelPickup(Rider rider, int stop)
        {
            if (!Riders.Contains(rider) || !CanOfferDuelPickup(rider, stop)) return false;
            rider.OriginStop = stop;
            rider.PickupDoor = BoardingDoor.Front;
            rider.PickupQueueSlot = 0;
            duelPickups.Add(rider);
            return true;
        }

        public bool Owns(Rider rider) => rider != null && rider.Boarded
            && !rider.Resolved && rider.BoardedBySeat == Seat;

        public bool HasOnboardFeature(PassengerFeature feature)
        {
            foreach (var rider in Riders)
                if (Owns(rider) && rider.HasFeature(feature)) return true;
            return false;
        }

        public bool CryingBabyAboard => HasOnboardFeature(PassengerFeature.CryingBaby);
        public bool BabyCalmedByGrandma => CryingBabyAboard && HasOnboardFeature(PassengerFeature.CalmsBaby);
        // A Fairy aboard freezes everyone's patience (her "time sparkle").
        public bool PatienceFrozen => HasOnboardFeature(PassengerFeature.ForestScout);
        public float CabinPatienceMultiplier => PatienceFrozen ? 0f : !CryingBabyAboard ? 1f
            : BabyCalmedByGrandma ? CalmPatienceMultiplier : CryingPatienceMultiplier;

        public bool HasCapacityFor(Rider p)
        {
            return p != null && p.Space > 0 && Load + p.Space <= Capacity;
        }

        // Validate boarding; input code also checks physical fit.
        public bool Board(Rider p)
        {
            if (p == null || Finished || p.Resolved || p.Boarded || !ContainsFloor(p.Origin)
                || !ContainsFloor(p.Destination) || p.Origin != Floor
                || p.OriginStop != Stop) return false;
            RevealQueue(Floor, Stop);
            if (!IsOffered(p) || p.Arrival > 0 || !HasCapacityFor(p)) return false;
            p.Boarded = true;
            p.BoardedBySeat = Seat;
            return true;
        }

        // ---------- Stops ----------
        // Keep queues stable while doors open/close and between the two duel views.
        public void AssignBoardingDoors()
        {
            var queues = new Dictionary<int, int>();
            foreach (Rider rider in Riders)
            {
                int key = rider.Origin * Stops + rider.OriginStop;
                if (revealedQueues.ContainsKey(key) || rider.Resolved || rider.Boarded
                    || rider.SpawnDelay > 0 || !IsPassengerTypeUnlocked(rider)) continue;
                queues.TryGetValue(key, out int slot);
                rider.PickupDoor = BoardingDoor.Front;
                rider.PickupQueueSlot = slot;
                queues[key] = slot + 1;
            }
        }

        public bool WaitsHere(Rider p) => p != null && !p.Boarded && !p.Resolved
            && ContainsFloor(p.Origin) && p.Origin == Floor && p.OriginStop == Stop;
        public bool AtDestination(Rider p) => p != null && p.Destination == Floor && p.DestinationStop == Stop;

        public int PickStop(int floor)
        {
            if (CenterStopsOnly) return CenterStop;
            int[] weights = StopWeights[Math.Max(0, Math.Min(Dimensions - 1, floor / FloorsPerDimension))];
            int total = 0;
            for (int stop = 0; stop < Stops; stop++)
                if (StopIsOpen(floor, stop)) total += weights[stop];
            if (total <= 0) return CenterStop;
            int roll = DestinationRandom.Next(total);
            for (int stop = 0; stop < Stops; stop++)
            {
                if (!StopIsOpen(floor, stop)) continue;
                roll -= weights[stop];
                if (roll < 0) return stop;
            }
            return CenterStop;
        }

        bool StopIsOpen(int floor, int stop) => stop == CenterStop || StopOpen == null || StopOpen(floor, stop);

        // Riders already aboard keep their stops; everyone else is (re)placed.
        // keepFloor leaves the queue the car is looking at in place.
        public void AssignStops(int keepFloor = -1)
        {
            // Tutorial transitions can move the other landings; keep the group
            // currently in view and reveal the moved queues in their new places.
            foreach (int key in new List<int>(revealedQueues.Keys))
                if (key / Stops != keepFloor) revealedQueues.Remove(key);
            foreach (var rider in Riders)
            {
                if (rider.Resolved || rider.Boarded || rider.Origin == keepFloor
                    || duelPickups != null && duelPickups.Contains(rider)) continue;
                rider.OriginStop = PickStop(rider.Origin);
                rider.DestinationStop = PickStop(rider.Destination);
            }
        }

        public static int DestinationFor(string kind, int origin)
        {
            if (origin < 0 || origin >= Floors) throw new ArgumentOutOfRangeException(nameof(origin));
            // Generate locally so a downward request cannot enter an earlier world.
            int firstFloor = origin / FloorsPerDimension * FloorsPerDimension;
            return firstFloor + DestinationFor(kind, origin - firstFloor, FloorsPerDimension - 1);
        }

        public static int DestinationFor(string kind, int origin, int highestFloor)
        {
            ValidateDestinationRange(origin, highestFloor);
            if (kind == "BOSS" || kind == "HANDYMAN") return RandomDestination(origin, highestFloor);

            // Ignore the elevator's direction: either side is equally likely.
            // At the building edges, choose the side that has floors available.
            bool goingUp = origin == 0 || origin < highestFloor && DestinationRandom.Next(2) == 0;
            int available = goingUp ? highestFloor - origin : origin;
            // Most rides are 1–3 floors, with occasional 4–6-floor detours.
            // Interview passengers keep short trips to suit their tight patience.
            int reach = Math.Min(available, kind == "INTERVIEW" ? 3 : 6);
            bool longerTrip = reach > 3 && DestinationRandom.Next(4) == 0;
            int distance = longerTrip ? DestinationRandom.Next(4, reach + 1)
                : DestinationRandom.Next(1, Math.Min(3, reach) + 1);
            return origin + (goingUp ? distance : -distance);
        }

        // Begin with the two straightforward office riders. New mechanics are
        // introduced alongside larger queues so the difficulty rises in clear steps.
        public bool IsPassengerTypeUnlocked(Rider rider)
        {
            if (rider == null) return false;
            // Each 90-second round starts with its world's complete mechanics.
            if (ActiveDimension >= 0) return ContainsFloor(rider.Origin);
            switch (rider.Kind)
            {
                case "COURIER":
                case "INTERVIEW":
                    return true;
                case "ELDERLY":
                    return Elapsed >= 30f || rider.Origin >= FloorsPerDimension * 2;
                case "PREGNANT":
                    return Elapsed >= 30f || rider.Origin >= FloorsPerDimension;
                case "BOSS":
                    return Elapsed >= 70f;
                case "HANDYMAN":
                    return Elapsed >= 90f || rider.Origin >= FloorsPerDimension * 2;
                case "GROUP":
                    return Elapsed >= 110f;
                default:
                    return true;
            }
        }

        // Skip a waiting passenger with the existing penalty.
        public bool Reject(Rider p)
        {
            if (Finished || !WaitsHere(p)) return false;
            RevealQueue(Floor, Stop);
            if (!IsOffered(p)) return false;
            p.Resolved = true; TurnedAway++; Score -= 15; return true;
        }

        // New landings introduce larger groups as the shift progresses.
        // Once shown, a landing keeps those exact passengers until they leave.
        public bool IsOffered(Rider candidate) => WaitsHere(candidate) && IsQueuedAtStop(candidate);

        List<Rider> QueueCandidatesAt(int floor, int stop)
        {
            var candidates = new List<Rider>();
            foreach (Rider rider in Riders)
                if (rider.Origin == floor && rider.OriginStop == stop && !rider.Resolved
                    && !rider.Boarded && rider.SpawnDelay <= 0 && IsPassengerTypeUnlocked(rider))
                    candidates.Add(rider);
            return candidates;
        }

        static int QueueRotation(int floor, int stop, int count)
        {
            if (count <= 0 || (floor == 0 && stop == CenterStop)) return 0;
            return (floor * Stops + stop) % count;
        }

        bool QueueIncludesCandidate(Rider candidate, List<Rider> candidates)
        {
            if (candidate == null || candidates.Count == 0) return false;
            int index = candidates.IndexOf(candidate);
            if (index < 0) return false;
            int rotation = QueueRotation(candidate.Origin, candidate.OriginStop, candidates.Count);
            int position = (index - rotation + candidates.Count) % candidates.Count;
            return position < Math.Min(OfferLimitAt(candidate.Origin), candidates.Count);
        }

        // Capture before showing a landing or changing its passengers. Merely
        // querying an unseen stop (for example for CPU navigation) stays read-only.
        public void RevealQueue(int floor, int stop)
        {
            if (duelPickups == null) RevealQueue(floor, stop, OfferLimitAt(floor), readyImmediately: false);
        }

        public void RevealPracticeQueue(int seatCount)
            => RevealQueue(Floor, Stop, PracticePassengersPerSeat * seatCount, readyImmediately: true);

        void RevealQueue(int floor, int stop, int offerLimit, bool readyImmediately)
        {
            if (!ContainsFloor(floor) || stop < 0 || stop >= Stops) return;
            int key = floor * Stops + stop;
            if (revealedQueues.ContainsKey(key)) return;
            var queue = new HashSet<Rider>();
            List<Rider> candidates = QueueCandidatesAt(floor, stop);
            int count = Math.Min(offerLimit, candidates.Count);
            int rotation = QueueRotation(floor, stop, candidates.Count);
            for (int i = 0; i < count; i++)
            {
                Rider rider = candidates[(rotation + i) % candidates.Count];
                // Capture the front queue order with the visible roster.
                rider.PickupDoor = BoardingDoor.Front;
                if (readyImmediately) rider.Arrival = 0f;
                rider.PickupQueueSlot = queue.Count;
                queue.Add(rider);
            }
            revealedQueues.Add(key, queue);
        }

        // Both camera views and boarding use the same remaining landing roster.
        public bool IsQueuedAtStop(Rider candidate)
        {
            if (candidate == null || candidate.Resolved || candidate.Boarded || candidate.SpawnDelay > 0
                || !ContainsFloor(candidate.Origin) || !ContainsFloor(candidate.Destination))
                return false;
            if (duelPickups != null) return duelPickups.Contains(candidate);
            int key = candidate.Origin * Stops + candidate.OriginStop;
            if (revealedQueues.TryGetValue(key, out HashSet<Rider> queue)) return queue.Contains(candidate);
            if (!IsPassengerTypeUnlocked(candidate)) return false;
            return QueueIncludesCandidate(candidate,
                QueueCandidatesAt(candidate.Origin, candidate.OriginStop));
        }

        // UFO beams may move one waiting rider to a nearby landing. Keep both
        // shared queue snapshots in sync so neither player sees a duplicate.
        public bool CanRelocateWaitingPassenger(Rider rider, int newFloor)
            => TryGetRelocationStop(rider, newFloor, out _);

        bool TryGetRelocationStop(Rider rider, int newFloor, out int targetStop)
        {
            targetStop = -1;
            if (rider == null || !Riders.Contains(rider) || !IsQueuedAtStop(rider)
                || !ContainsFloor(newFloor) || rider.Origin == newFloor) return false;

            int preferredStop = rider.OriginStop;
            if (HasRoomForRelocatedPassenger(newFloor, preferredStop))
            {
                targetStop = preferredStop;
                return true;
            }
            for (int stop = 0; stop < Stops; stop++)
                if (HasRoomForRelocatedPassenger(newFloor, stop))
                {
                    targetStop = stop;
                    return true;
                }
            return false;
        }

        bool HasRoomForRelocatedPassenger(int floor, int stop)
        {
            if (!StopIsOpen(floor, stop)) return false;
            // The UFO can move a rider to another stop on an occupied floor.
            // Regular offers still spread out to one pickup per floor.
            if (duelPickups != null) return !duelPickups.Exists(rider => !rider.Boarded
                && !rider.Resolved && rider.Origin == floor && rider.OriginStop == stop);
            int key = floor * Stops + stop;
            if (!revealedQueues.TryGetValue(key, out HashSet<Rider> queue))
                return QueueCandidatesAt(floor, stop).Count < OfferLimitAt(floor);
            int waiting = 0;
            foreach (Rider queued in queue)
                if (queued != null && !queued.Boarded && !queued.Resolved && queued.SpawnDelay <= 0)
                    waiting++;
            return waiting < OfferLimitAt(floor);
        }

        public bool TryRelocateWaitingPassenger(Rider rider, int newFloor)
        {
            if (!TryGetRelocationStop(rider, newFloor, out int targetStop)) return false;
            int oldKey = rider.Origin * Stops + rider.OriginStop;

            // Freeze the visible destination group before adding the passenger.
            // Both elevators share this snapshot, including newly revealed stops.
            RevealQueue(newFloor, targetStop);
            if (revealedQueues.TryGetValue(oldKey, out HashSet<Rider> oldQueue)) oldQueue.Remove(rider);
            rider.Origin = newFloor;
            rider.OriginStop = targetStop;
            if (rider.Destination == newFloor)
            {
                rider.Destination = ActiveDimension < 0
                    ? DestinationFor(rider.Kind, newFloor)
                    : MinFloor + DestinationFor(rider.Kind, newFloor - MinFloor, MaxFloor - MinFloor);
                rider.DestinationStop = PickStop(rider.Destination);
            }
            if (duelPickups != null) return true;
            int newKey = newFloor * Stops + targetStop;
            if (revealedQueues.TryGetValue(newKey, out HashSet<Rider> newQueue))
                newQueue.Add(rider);

            var occupiedSlots = new HashSet<int>();
            foreach (Rider waiting in revealedQueues[newKey])
                if (waiting != rider && !waiting.Boarded && !waiting.Resolved && waiting.SpawnDelay <= 0)
                    occupiedSlots.Add(waiting.PickupQueueSlot);
            int slot = 0;
            while (occupiedSlots.Contains(slot)) slot++;
            rider.PickupQueueSlot = slot;
            rider.PickupDoor = BoardingDoor.Front;
            return true;
        }

        // Resolve an onboard passenger with the eject penalty.
        public bool Remove(Rider p)
        {
            if (Finished || !Owns(p)) return false;
            p.Boarded = false; p.BoardedBySeat = -1; p.Resolved = true;
            TurnedAway++; Score -= 40; return true;
        }

        // Called only when the car truly leaves, so reopening a closing door
        // still lets the player rescue somebody at their requested floor.
        // Penalize riders whose requested stop is being passed.
        public int LeaveFloor()
        {
            int missedHere = 0;
            foreach (var p in Riders)
            {
                if (!Owns(p) || !AtDestination(p)) continue;
                p.Mood = Math.Max(0, p.Mood - 1);
                p.Status = "You passed my floor!";
                Score -= MissedStopPenalty; missedHere++;
            }
            return missedHere;
        }

        // Advance the shift and passenger patience clocks.
        public int Tick(float dt, bool stopped, bool tickWaiting = true)
        {
            if (Finished || dt <= 0) return 0;
            if (stopped) RevealQueue(Floor, Stop);
            // A large frame must not simulate past the deadline.
            dt = Math.Min(dt, TimeLeft);
            TimeLeft = Math.Max(0, TimeLeft - dt);
            if (OwnsPassengerPoolClock)
                foreach (var rider in Riders)
                    if (!rider.Resolved && rider.SpawnDelay > 0)
                        rider.SpawnDelay = Math.Max(0, rider.SpawnDelay - dt);
            float cabinPatienceMultiplier = CabinPatienceMultiplier;
            int waitingMisses = 0;
            foreach (var p in Riders)
            {
                if (p.Resolved) continue;
                if (Owns(p)) p.Remaining = Math.Max(0, p.Remaining - dt * cabinPatienceMultiplier);
                else if (!p.Boarded && tickWaiting && stopped && IsOffered(p))
                {
                    float waiting = dt;
                    if (p.Arrival > 0) { waiting = Math.Max(0, dt - p.Arrival); p.Arrival = Math.Max(0, p.Arrival - dt); }
                    p.Remaining = Math.Max(0, p.Remaining - waiting);
                    if (p.Remaining <= 0) { p.Resolved = true; waitingMisses++; }
                }
            }
            AddWaitingMisses(waitingMisses);
            return waitingMisses;
        }

        // When two cars wait at the same floor, each shares responsibility for
        // a timed-out passenger even though the queue's patience ticks once.
        public void AddWaitingMisses(int count)
        {
            if (count <= 0) return;
            Missed += count;
            Score -= WaitingTimeoutPenalty * count;
        }

        // Arrival only opens the doors. Delivery is deliberately manual: the
        // player must drag each onboard party out to deliver them.
        // Change floors; delivery remains manual.
        public int Arrive(int floor, int stop = CenterStop)
        {
            if (!ContainsFloor(floor)) throw new ArgumentOutOfRangeException(nameof(floor));
            Floor = floor;
            Stop = Math.Max(0, Math.Min(Stops - 1, stop));
            if (floor > PeakFloor)
            {
                PeakFloor = floor;
                PeakTime = Duration - TimeLeft;
            }
            int waitingToExit = 0;
            foreach (var p in Riders)
            {
                if (Owns(p) && AtDestination(p)) waitingToExit++;
            }
            return waitingToExit;
        }

        // Patience and mood determine the base value of a delivery.
        public int BaseDeliveryPoints(Rider rider)
        {
            if (rider == null) return 0;
            int reward = rider.Remaining > 0
                ? 100 + (int)(50 * rider.Remaining / Math.Max(.001f, rider.Patience))
                : LateDeliveriesScore ? 25 : 0;
            return rider.Mood == 1 ? reward / 2 : reward;
        }

        public int DeliveryPoints(Rider rider)
        {
            if (rider == null) return 0;
            int points = BaseDeliveryPoints(rider);
            if (rider.Remaining > 0f && rider.Mood > 0)
                points += rider.Bonus + rider.ContestedPickupBonus;
            return points;
        }

        // Resolve a delivery and calculate its reward or penalty.
        public OffboardResult Offboard(Rider p)
        {
            if (Finished || !Owns(p)) return OffboardResult.None;
            p.Boarded = false; p.BoardedBySeat = -1; p.Resolved = true; Delivered++;
            if (!AtDestination(p))
            {
                p.Mood = 0; p.Status = "Wrong floor!"; Score -= 60;
                return OffboardResult.WrongFloor;
            }

            bool onTime = p.Remaining > 0;
            int reward = DeliveryPoints(p);
            if (onTime && p.Mood > 0) Happy++;
            Score += reward;
            p.Status = onTime && p.Mood > 0 ? "Made it!" : "Finally...";
            return onTime && p.Mood > 0 ? OffboardResult.Happy : OffboardResult.Late;
        }
    }
}
