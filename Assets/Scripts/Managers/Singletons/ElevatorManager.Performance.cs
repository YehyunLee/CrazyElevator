using UnityEngine;
using CrazyElevator.Shared;

namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;

    // The promotion story as live pressure, so standing still is never safe:
    //   Job Security: the Boss's mood drains while you are not delivering.
    //     Deliveries refill it (pickups a little). Empty means the Boss is furious
    //     and fines you every 1.5 s until your next delivery.
    //   Performance Review (ElevatorMatch, 1:00 left): the trailing operator gets a
    //     Second Chance: an 8 s speed boost and double points on the next delivery.
    // Live competitive rounds only; the tutorial and solo practice are exempt.
    public sealed partial class ElevatorManager
    {
        const float JobSecurityDrainSeconds = 22f;
        const float SlackFineInterval = 1.5f;
        const int SlackFine = 10;
        const float SecondChanceSeconds = 8f;

        float jobSecurity = 1f;
        float slackFineClock;
        bool jobWarningShown, secondChancePending;

        internal float JobSecurity => jobSecurity;

        bool PerformanceLive => Match != null && Match.Running && Match.HasCompetitiveOpponent
            && !MenuManager.TutorialActive && round != null && !round.Finished && !paused
            && phase != Phase.Intro && phase != Phase.Countdown && phase != Phase.Results;

        // The Boss's live performance grade: A+ right after a delivery, sliding
        // through A, B, C and D while you slack, and F once the fines start.
        internal string BossGrade => jobSecurity > .85f ? "A+" : jobSecurity > .68f ? "A" : jobSecurity > .5f ? "B"
            : jobSecurity > .33f ? "C" : jobSecurity > 0f ? "D" : "F";

        internal string BossMoodText => jobSecurity <= 0f ? "GRADE F · FINED!" : "BOSS GRADE: " + BossGrade;

        internal Color BossMoodColour => jobSecurity > .68f ? new Color32(130, 214, 120, 255)
            : jobSecurity > .5f ? new Color32(190, 214, 100, 255)
            : jobSecurity > .33f ? MenuPresentation.Brass
            : jobSecurity > 0f ? new Color32(255, 150, 60, 255) : MenuPresentation.Coral;

        void TickPerformance(float dt)
        {
            if (!PerformanceLive || dt <= 0f) return;
            jobSecurity = Mathf.Max(0f, jobSecurity - dt / JobSecurityDrainSeconds);
            if (jobSecurity < .33f && !jobWarningShown)
            {
                jobWarningShown = true;
                if (!IsNpc) ShowActionFeedback("GRADE D! THE BOSS IS WATCHING · DELIVER SOMEONE!", false, true);
            }
            if (jobSecurity > 0f) return;
            slackFineClock -= dt;
            if (slackFineClock > 0f) return;
            slackFineClock = SlackFineInterval;
            int fine = Mathf.Min(SlackFine, Mathf.Max(0, round.Score));
            if (fine <= 0) return;
            round.Score -= fine;
            ShowScorePenalty("GRADE F! SLACKING -" + fine, fine);
        }

        void RefillJobSecurity(OffboardResult result, int points)
        {
            if (result == OffboardResult.Happy && points > 0) jobSecurity = 1f;
            else if (points > 0) jobSecurity = Mathf.Max(jobSecurity, .6f);
            else return;
            jobWarningShown = false;
            slackFineClock = 0f;
        }

        void NudgeJobSecurity(float amount)
        {
            jobSecurity = Mathf.Clamp01(jobSecurity + amount);
            if (jobSecurity >= .33f) jobWarningShown = false;
        }

        void ResetPerformance()
        {
            jobSecurity = 1f;
            slackFineClock = 0f;
            jobWarningShown = false;
            secondChancePending = false;
        }

        // Performance Review comeback for the trailing operator.
        internal void GrantSecondChance()
        {
            expressBoostTime = SecondChanceSeconds;
            secondChancePending = true;
            jobSecurity = 1f;
            ShowActionFeedback("SECOND CHANCE! SPEED BOOST + DOUBLE POINTS NEXT DROP", true, true);
            EmitConfetti(CarTopWorld(), 24, .9f);
            AddCarSquashImpulse(new Vector2(-1.4f, 2.2f));
        }

        internal void PraiseEmployeeOfTheMonth()
        {
            ShowActionFeedback("EMPLOYEE OF THE MONTH! KEEP IT UP", true);
            EmitSparkles(CarTopWorld(), 10, new Color32(255, 214, 72, 255));
        }

        // Called with every delivery: refills the Boss's mood and pays out a
        // pending Second Chance.
        void ApplyPerformanceDelivery(OffboardResult result, int points)
        {
            RefillJobSecurity(result, points);
            if (!secondChancePending || result != OffboardResult.Happy || points <= 0) return;
            secondChancePending = false;
            AwardBumpPoints(points, CarTopWorld());
            ShowActionFeedback("DOUBLE POINTS! +" + points, true, true);
            SfxManager.Instance?.PlayComboCoin(7, .7f);
        }
    }
}
