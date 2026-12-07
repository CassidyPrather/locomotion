using System;
using System.Numerics;
using NUnit.Framework;
using static Wirenook.Locomotion.Tests.GaitTestSupport;

namespace Wirenook.Locomotion.Tests
{
    public class FlightCycleTests
    {
        private const int Samples = 24;

        private static readonly (float right, float forward)[] Velocities =
        {
            (0f, 0f), (0f, 2f), (0f, 4f), (0f, 7f), (0f, -2f), (0f, -4f), (2f, 0f), (4f, 0f), (-4f, 0f), (2f, 4f), (2f, -2f),
        };

        private static float PitchOf(Quaternion rotation) => MathF.Asin(Rot.Apply(rotation, Vector3.UnitY).Z);

        [Test]
        public void AFlierIsOffTheGroundAndItsLegsReachItsFeet()
        {
            foreach (var style in GaitStyles.All)
            {
                foreach (FlightMoment moment in Enum.GetValues(typeof(FlightMoment)))
                {
                    foreach (var (right, forward) in Velocities)
                    {
                        if (moment != FlightMoment.Level && (right != 0f || forward != 0f)) continue;
                        foreach (float share in new[] { 1f, 0.35f })
                        {
                            var flight = new FlightCycle(style.Profile, Body, right, forward, moment, share);
                            AreClose(flight.Evaluate(0f).LeftFoot.Ankle, flight.Evaluate(1f).LeftFoot.Ankle, 1e-5f, "loops");
                            for (int i = 0; i < Samples; i++)
                            {
                                float phase = (float)i / Samples;
                                var pose = flight.Evaluate(phase);
                                string where = style.Name + " " + moment + " at (" + right + ", " + forward + ") x" + share + ", phase " + phase;
                                var frames = BipedFrames.Solve(pose, Body);
                                Assert.IsFalse(frames.LeftLeg.Clamped || frames.RightLeg.Clamped, where + ": legs reach");
                                foreach (var side in new[] { Side.Left, Side.Right })
                                {
                                    Assert.AreEqual(FootContact.None, pose.Foot(side).Contact, where);
                                    Assert.Greater(pose.Foot(side).Ankle.Y, Body.AnkleHeight + 0.02f, where + ": " + side + " foot is off what it stands on");
                                }
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void ItTipsTheWayItGoesAndFurtherTheFasterItGoes()
        {
            var profile = new GaitProfile();
            float Pitch(float forward) => PitchOf(new FlightCycle(profile, Body, 0f, forward).Evaluate(0.1f).PelvisRotation);
            Assert.AreEqual(0f, Pitch(0f), 1e-4f, "hanging in place it is upright");
            Assert.Greater(Pitch(2f), 8f * Rot.Deg, "ahead at a walk");
            Assert.Greater(Pitch(4f), Pitch(2f) + 8f * Rot.Deg, "further at a run");
            Assert.Greater(Pitch(7f), Pitch(4f), "and further still");
            Assert.LessOrEqual(Pitch(30f), FlightCycle.TipMost * Rot.Deg + 1e-4f, "but never on its face");
            Assert.Less(Pitch(-4f), -8f * Rot.Deg, "back, backing away");

            var right = new FlightCycle(profile, Body, 4f, 0f).Evaluate(0.1f);
            var left = new FlightCycle(profile, Body, -4f, 0f).Evaluate(0.1f);
            Assert.Greater(Rot.Apply(right.PelvisRotation, Vector3.UnitY).X, 0.15f, "banked into travel to the right");
            Assert.Less(Rot.Apply(left.PelvisRotation, Vector3.UnitY).X, -0.15f, "and to the left");
        }

        [Test]
        public void TheLegsTrailAndTheGazeStaysAhead()
        {
            var profile = new GaitProfile();
            var hover = new FlightCycle(profile, Body, 0f, 0f).Evaluate(0.1f);
            var ahead = new FlightCycle(profile, Body, 0f, 4f).Evaluate(0.1f);
            foreach (var side in new[] { Side.Left, Side.Right })
            {
                Assert.Less(ahead.Foot(side).Ankle.Z, hover.Foot(side).Ankle.Z - 0.2f, side + " foot trails behind");
                Assert.Greater(ahead.Foot(side).Ankle.Y, hover.Foot(side).Ankle.Y, side + " foot rises as the body tips");
            }

            Assert.Less(PitchOf(ahead.HeadRotation), 0.35f * PitchOf(ahead.PelvisRotation), "the head holds back most of the tip");
            Assert.Less(ahead.LeftArm.Swing, -15f * Rot.Deg, "arms swept back going ahead");
        }

        [Test]
        public void RisingAndSinkingAreDifferentShapes()
        {
            var profile = new GaitProfile();
            var level = new FlightCycle(profile, Body, 0f, 0f).Evaluate(0.2f);
            var rising = new FlightCycle(profile, Body, 0f, 0f, FlightMoment.Rising).Evaluate(0.2f);
            var sinking = new FlightCycle(profile, Body, 0f, 0f, FlightMoment.Sinking).Evaluate(0.2f);
            // A little: the lift going up was lowered until the knee no longer stood out in front (7 mm at the ankle on this body).
            Assert.Greater(rising.RightFoot.Ankle.Y, level.RightFoot.Ankle.Y + 0.005f, "a knee comes up going up");
            Assert.Greater(sinking.LeftFoot.Ankle.Y, level.LeftFoot.Ankle.Y + 0.02f, "both knees bend coming down");
            Assert.Greater(sinking.RightFoot.Ankle.X - sinking.LeftFoot.Ankle.X, level.RightFoot.Ankle.X - level.LeftFoot.Ankle.X, "and the feet part");
            Assert.Greater(sinking.LeftArm.Spread, rising.LeftArm.Spread, "arms out coming down");
        }

        [Test]
        public void ATrackedBodyTipsLessAndKeepsItsOwnChestAndArms()
        {
            var tracked = new GaitProfile().ForTrackedUpperBody();
            var pose = new FlightCycle(tracked, Body, 0f, 4f, FlightMoment.Level, 0.35f).Evaluate(0.3f);
            var whole = new FlightCycle(new GaitProfile(), Body, 0f, 4f).Evaluate(0.3f);
            AreClose(Quaternion.Identity, pose.ChestRotation, 1e-4f, "chest stays square");
            AreClose(Quaternion.Identity, pose.HeadRotation, 1e-4f, "head stays where it is held");
            Assert.AreEqual(tracked.ArmSpread * Rot.Deg, pose.LeftArm.Spread, 1e-5f, "arms stay down");
            Assert.Less(PitchOf(pose.PelvisRotation), 0.5f * PitchOf(whole.PelvisRotation), "the hips tip a share of it");
            Assert.Greater(PitchOf(pose.PelvisRotation), 5f * Rot.Deg, "but they do tip");
        }
    }
}
