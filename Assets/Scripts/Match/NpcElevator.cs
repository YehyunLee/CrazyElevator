using UnityEngine;
using CrazyElevator.Managers;

namespace CrazyElevator.Match
{
    using Game = CrazyElevator.Managers.ElevatorManager;

    // The CPU chooses a route; boarding, drop-offs, and doors use the shared game flow.
    public sealed class NpcElevator : MonoBehaviour
    {
        public Game game;

        void Update()
        {
            if (game != null && GameManager.Instance != null
                && GameManager.Instance.IsAbilityIntroActor(game)) return;
            // Tutorial mode owns the match until the player has completed it.
            // Keep the CPU from boarding, travelling, or making decisions early.
            if (MenuManager.TutorialActive) return;
            if (game == null || game.Match == null || !game.Match.Running
                || game.Match.Paused || game.Match.DimensionRevealActive
                || game.DimensionRevealActive || game.CountdownPlaying || game.ShiftFinished) return;
            if (game.Traveling)
            {
                game.NpcDriveToStop();
            }
        }
    }
}
