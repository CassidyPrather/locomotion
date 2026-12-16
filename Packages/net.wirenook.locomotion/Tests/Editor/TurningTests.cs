using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using static Wirenook.Locomotion.Tests.GaitTestSupport;

namespace Wirenook.Locomotion.Tests
{
    /// <summary>A gait that turns as it goes, and turning on the spot.</summary>
    public class TurningTests
    {
        private const int Samples = 400;

        /// <summary>Ahead, behind, across and on the spot, each turning both ways, gently and hard.</summary>
        private static IEnumerable<GaitRequest> Turning()
        {
            (float right, float forward)[] velocities =
            {
                (0f, 0f), (0f, 0.7f), (0f, 2f), (0f, 4f), (0f, 6f), (2f, 0f), (0f, -2f), (2f, 2f), (-2f, 4f),
            };
            foreach (var (right, forward) in velocities)
            {
                foreach (float degrees in new[] { 90f, -90f, 180f, -180f })
                    yield return GaitRequest.FromVelocity(right, forward, degrees);
            }
        }

        private static string Describe(GaitRequest request) =>
            GaitTestSupport.Describe(request) + " turning " + (request.TurnRate / Rot.Deg) + " deg/s";

        private static float Yaw(Quaternion rotation)
        {
            var ahead = Rot.Apply(rotation, Vector3.UnitZ);
            return MathF.Atan2(ahead.X, ahead.Z);
        }

        [Test]
        public void PlantedFootStaysPutOnTheGroundWhileTheBodyTurns()
        {
            foreach (var request in Turning())
            {
                var cycle = new GaitCycle(new GaitProfile(), Body, request);
                const float step = 1e-3f;
                float dt = step * cycle.Duration;
                // Over dt the root goes its velocity along the arc and turns:
                // where it is then, in its frame now, to second order.
                var turnedHalf = Rot.Yaw(0.5f * request.TurnRate * dt);
                var moved = Rot.Apply(turnedHalf, cycle.RootVelocity * dt);
                var turned = Rot.Yaw(request.TurnRate * dt);
                int checkedSamples = 0;
                for (int i = 0; i < Samples; i++)
                {
                    float phase = (float)i / Samples;
                    var now = cycle.Evaluate(phase);
                    var next = cycle.Evaluate(phase + step);
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        var a = now.Foot(side);
                        var b = next.Foot(side);
                        if (a.Contact == FootContact.None || a.Contact != b.Contact) continue;
                        string where = Describe(request) + " " + side + " at " + phase;
                        // The same point of the ground, seen from the root now.
                        var there = moved + Rot.Apply(turned, b.ContactPoint);
                        AreClose(a.ContactPoint, there, 5e-5f, where + " contact");
                        Assert.AreEqual(0f, a.ContactPoint.Y, 1e-5f, where + " contact on the ground");
                        Assert.AreEqual(Yaw(a.Rotation), Yaw(b.Rotation) + request.TurnRate * dt, 1e-4f, where + " heading over the ground");
                        checkedSamples++;
                    }
                }

                Assert.Greater(checkedSamples, (int)(1.5f * cycle.Timing.DutyFactor * Samples), Describe(request) + ": stance was sampled");
            }
        }

        [Test]
        public void TurningLoopsAndIsContinuous()
        {
            foreach (var request in Turning())
            {
                var cycle = new GaitCycle(new GaitProfile(), Body, request);
                string where = Describe(request);
                foreach (var side in new[] { Side.Left, Side.Right })
                {
                    AreClose(cycle.Evaluate(0f).Foot(side).Ankle, cycle.Evaluate(1f).Foot(side).Ankle, 1e-5f, where + " loops");
                    AreClose(cycle.Evaluate(0f).Foot(side).Rotation, cycle.Evaluate(1f).Foot(side).Rotation, 1e-5f, where + " loops");
                }

                const int steps = 4000;
                float allowed = 40f * cycle.Duration / steps;
                var previous = cycle.Evaluate(-1f / steps);
                for (int i = 0; i <= steps; i++)
                {
                    var pose = cycle.Evaluate((float)i / steps);
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        AreClose(previous.Foot(side).Ankle, pose.Foot(side).Ankle, allowed, where + " " + side + " at step " + i);
                        AreClose(previous.Foot(side).Rotation, pose.Foot(side).Rotation, 0.02f, where + " " + side + " at step " + i);
                    }

                    previous = pose;
                }
            }
        }

        [Test]
        public void TurningFeetStayAboveTheGroundAndWithinReach()
        {
            foreach (var request in Turning())
            {
                var cycle = new GaitCycle(new GaitProfile(), Body, request);
                for (int i = 0; i < Samples; i++)
                {
                    float phase = (float)i / Samples;
                    var pose = cycle.Evaluate(phase);
                    string where = Describe(request) + " at " + phase;
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        foreach (var point in SolePoints(pose.Foot(side))) Assert.GreaterOrEqual(point.Y, -1e-4f, where + " " + side);
                    }

                    var frames = BipedFrames.Solve(pose, Body);
                    Assert.IsFalse(frames.LeftLeg.Clamped, where + " left leg reaches");
                    Assert.IsFalse(frames.RightLeg.Clamped, where + " right leg reaches");
                }
            }
        }

        [Test]
        public void EveryStyleTurnsWithItsFeetOnTheGroundAndInReach()
        {
            // The turns the bake makes, at its rate, both ways for good measure.
            foreach (var style in GaitStyles.All)
            {
                foreach (var profile in new[] { style.Profile, style.Profile.ForTrackedUpperBody() })
                {
                    foreach (float forward in new[] { 0f, 0.7f, 2f, 3f, 4f, 6f })
                    {
                        foreach (float degrees in new[] { 90f, -90f })
                        {
                            var request = GaitRequest.FromVelocity(0f, forward, degrees);
                            var cycle = new GaitCycle(profile, Body, request);
                            for (int i = 0; i < 100; i++)
                            {
                                var pose = cycle.Evaluate(i / 100f);
                                string where = style.Name + " " + Describe(request) + " at " + i / 100f;
                                foreach (var side in new[] { Side.Left, Side.Right })
                                {
                                    foreach (var point in SolePoints(pose.Foot(side))) Assert.GreaterOrEqual(point.Y, -1e-4f, where + " " + side);
                                }

                                var frames = BipedFrames.Solve(pose, Body);
                                Assert.IsFalse(frames.LeftLeg.Clamped || frames.RightLeg.Clamped, where + " legs reach");
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void TheFollowThroughTurnsOnePartAndLeavesTheFeet()
        {
            var profile = new GaitProfile();
            var still = Posture.Stand(profile, Body, 0f, 0f);
            float angle = 10f * Rot.Deg;
            var head = Posture.Turned(profile, Body, angle, 0f, 0f);
            var hips = Posture.Turned(profile, Body, 0f, 0f, -angle);
            AreClose(Rot.Yaw(angle), head.HeadRotation, 1e-5f, "head turned");
            AreClose(still.ChestRotation, head.ChestRotation, 1e-5f, "chest left as it was");
            AreClose(Rot.Yaw(-angle), hips.PelvisRotation, 1e-5f, "hips turned");
            AreClose(still.HeadRotation, hips.HeadRotation, 1e-5f, "head left as it was");
            AreClose(still.LeftFoot.Ankle, hips.LeftFoot.Ankle, 1e-6f, "feet stay");
            var frames = BipedFrames.Solve(hips, Body);
            Assert.IsFalse(frames.LeftLeg.Clamped || frames.RightLeg.Clamped, "legs reach the feet with the hips turned");
        }

        [Test]
        public void TurningLeftIsTheMirrorOfTurningRight()
        {
            foreach (var request in Turning())
            {
                var cycle = new GaitCycle(new GaitProfile(), Body, request);
                var mirrored = new GaitCycle(new GaitProfile(), Body, request.Mirrored());
                for (int i = 0; i < 50; i++)
                {
                    float phase = i / 50f;
                    var pose = cycle.Evaluate(phase);
                    var other = mirrored.Evaluate(phase + 0.5f);
                    string where = Describe(request) + " at " + phase;
                    AreClose(Mirror(pose.LeftFoot.Ankle), other.RightFoot.Ankle, 1e-4f, where + " ankle");
                    AreClose(Mirror(pose.LeftFoot.Rotation), other.RightFoot.Rotation, 1e-3f, where + " foot rotation");
                    AreClose(Mirror(pose.PelvisPosition), other.PelvisPosition, 1e-4f, where + " pelvis");
                }
            }
        }

        /// <summary>How far a foot's flat-footed ankle travels over the ground's frame through one stance, in metres.</summary>
        private static float StanceTravel(GaitCycle cycle, Side side)
        {
            float duty = cycle.Timing.DutyFactor;
            float start = side == Side.Left ? 0f : 0.5f;
            var landed = cycle.Evaluate(start + 0.05f * duty).Foot(side).Ankle;
            var leaving = cycle.Evaluate(start + 0.95f * duty).Foot(side).Ankle;
            return (new Vector3(leaving.X - landed.X, 0f, leaving.Z - landed.Z)).Length();
        }

        [Test]
        public void TheInsideStepIsShorterAndTheOutsideOneLonger()
        {
            foreach (float speed in new[] { 0.7f, 2f, 4f })
            {
                var straight = new GaitCycle(new GaitProfile(), Body, GaitRequest.FromVelocity(0f, speed));
                var right = new GaitCycle(new GaitProfile(), Body, GaitRequest.FromVelocity(0f, speed, 90f));
                string where = speed + " m/s turning right";
                float plain = StanceTravel(straight, Side.Left);
                float shorter = right.Duration / straight.Duration;
                Assert.Less(StanceTravel(right, Side.Right), 0.995f * plain * shorter, where + ": the right foot, inside, goes less far");
                Assert.Greater(StanceTravel(right, Side.Left), 1.005f * plain * shorter, where + ": the left foot, outside, further");
                // As much shorter and longer as the feet are inside and outside the arc the root goes round.
                float radius = speed / (90f * Rot.Deg);
                float apart = MathF.Abs(right.Evaluate(0.5f * right.Timing.DutyFactor).LeftFoot.Ankle.X -
                                        right.Evaluate(0.5f + 0.5f * right.Timing.DutyFactor).RightFoot.Ankle.X);
                Assert.AreEqual((radius - 0.5f * apart) / (radius + 0.5f * apart),
                    StanceTravel(right, Side.Right) / StanceTravel(right, Side.Left), 0.03f, where + ": in proportion to the radius");
            }
        }

        [Test]
        public void FeetLandTurnedIntoTheArcAndLeaveTurnedOutOfIt()
        {
            foreach (float speed in new[] { 0f, 0.7f, 2f, 4f })
            {
                var straight = new GaitCycle(new GaitProfile(), Body, GaitRequest.FromVelocity(0f, speed));
                var right = new GaitCycle(new GaitProfile(), Body, GaitRequest.FromVelocity(0f, speed, 90f));
                float duty = right.Timing.DutyFactor;
                string where = speed + " m/s turning right";
                float landing = Yaw(right.Evaluate(0.001f).LeftFoot.Rotation) - Yaw(straight.Evaluate(0.001f).LeftFoot.Rotation);
                float leaving = Yaw(right.Evaluate(duty - 0.001f).LeftFoot.Rotation) - Yaw(straight.Evaluate(duty - 0.001f).LeftFoot.Rotation);
                Assert.Greater(landing, 3f * Rot.Deg, where + ": lands turned right");
                Assert.Less(leaving, -3f * Rot.Deg, where + ": leaves turned left of where it landed");
                Assert.AreEqual((0.5f * right.Timing.StanceDuration - 0.001f * right.Duration) * right.Request.TurnRate, landing, 1e-3f, where + ": half the stance's turn either way");
            }
        }

        [Test]
        public void TurningOnTheSpotTakesSmallQuickSteps()
        {
            foreach (float degrees in new[] { 45f, 90f, 180f })
            {
                var cycle = new GaitCycle(new GaitProfile(), Body, GaitRequest.FromVelocity(0f, 0f, degrees));
                string where = "on the spot at " + degrees + " deg/s";
                Assert.LessOrEqual(cycle.Duration * degrees * Rot.Deg, GaitTiming.MaxTurnPerCycle + 1e-4f, where + ": steps often enough");
                Assert.AreEqual(Vector3.Zero, cycle.RootVelocity, where);
                float highest = 0f, widest = 0f;
                bool lifted = false;
                for (int i = 0; i < Samples; i++)
                {
                    var pose = cycle.Evaluate((float)i / Samples);
                    foreach (var side in new[] { Side.Left, Side.Right })
                    {
                        var foot = pose.Foot(side);
                        lifted |= foot.Contact == FootContact.None;
                        highest = MathF.Max(highest, foot.Ankle.Y - Body.AnkleHeight);
                        widest = MathF.Max(widest, new Vector3(foot.Ankle.X, 0f, foot.Ankle.Z).Length());
                    }
                }

                Assert.IsTrue(lifted, where + ": the feet step");
                Assert.Greater(highest, 0.01f, where + ": clear of the floor");
                Assert.Less(highest, 0.06f * Body.LegLength, where + ": but only just");
                Assert.Less(widest, Body.HipWidth + 0.5f * Body.FootLength, where + ": under the body");
            }
        }

        [Test]
        public void NoTurnIsTheStraightGait()
        {
            foreach (var request in Requests())
            {
                var straight = new GaitCycle(new GaitProfile(), Body, request);
                var unturned = new GaitCycle(new GaitProfile(), Body, new GaitRequest(request.Speed, request.Direction, 0f));
                for (int i = 0; i < 20; i++)
                {
                    float phase = i / 20f;
                    AreClose(straight.Evaluate(phase).LeftFoot.Ankle, unturned.Evaluate(phase).LeftFoot.Ankle, 1e-6f, Describe(request));
                }
            }
        }
    }
}
