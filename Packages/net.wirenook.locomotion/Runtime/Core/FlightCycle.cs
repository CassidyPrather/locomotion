using System;
using System.Numerics;

namespace Wirenook.Locomotion
{
    /// <summary>What a body held up by nothing is doing about its height.</summary>
    public enum FlightMoment
    {
        /// <summary>Holding its height: hovering in place, or travelling level.</summary>
        Level,

        /// <summary>Going up: drawn out long, one knee lifted, the toes pointed at where it came from.</summary>
        Rising,

        /// <summary>Coming down: both knees bent and apart, arms out, as if feeling for the ground.</summary>
        Sinking,
    }

    /// <summary>
    /// A body that flies. It stands on nothing, so nothing in it steps: the
    /// whole figure is one held shape that tips toward where it is going,
    /// with the legs trailing behind the hips and the gaze held level, and
    /// a slow drift through the limbs so that it is not a statue carried
    /// about.
    ///
    /// Standing still in the air it hangs upright, one knee a little
    /// lifted and both feet pointed. Travelling, it tips about the middle
    /// of the trunk: further the faster it goes ahead, a little back when
    /// it backs away, and banked into travel sideways. The feet never come
    /// down to the height they stand at, so whatever holds the wearer up
    /// (a platform under them, in net.wirenook.locomotion's flight) is
    /// never seen to be stood on.
    /// </summary>
    public sealed class FlightCycle : IPoseCycle
    {
        private const float Tau = 2f * MathF.PI;

        /// <summary>The arm spread the shapes below were drawn at; the profile's AirReach scales the upper body from there.</summary>
        private const float ReferenceReach = 30f;

        /// <summary>Degrees tipped ahead at <see cref="FullSpeed"/>, and the most at any speed.</summary>
        public const float TipAhead = 36f, TipMost = 52f;

        /// <summary>Degrees tipped back backing away at <see cref="FullSpeed"/>, and banked travelling sideways at it.</summary>
        public const float TipBack = 16f, Bank = 20f;

        /// <summary>Metres per second at which the tips above are reached: VRChat's run.</summary>
        public const float FullSpeed = 4f;

        private readonly GaitProfile _profile;
        private readonly BodyProportions _body;
        private readonly FlightMoment _moment;
        private readonly Vector3 _velocity;
        private readonly float _share;

        /// <param name="right">Metres per second to the right.</param>
        /// <param name="forward">Metres per second ahead.</param>
        /// <param name="tipShare">
        /// How much of the tip the body takes: 1 for a body the animation
        /// has to itself, less for one whose head and hands are held where
        /// their wearer holds them.
        /// </param>
        public FlightCycle(GaitProfile profile, BodyProportions body, float right, float forward,
            FlightMoment moment = FlightMoment.Level, float tipShare = 1f)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (!body.IsValid) throw new ArgumentException("Body proportions must all be positive.", nameof(body));
            _profile = profile;
            _body = body;
            _moment = moment;
            _velocity = new Vector3(right, 0f, forward);
            _share = Shaping.Clamp01(tipShare);
        }

        /// <summary>Slow: it drifts, it does not flap.</summary>
        public float Duration => 3.2f;

        public Vector3 RootVelocity => _velocity;

        /// <summary>Radians the trunk is tipped ahead (negative, back) at a forward speed, before the share is taken.</summary>
        public static float PitchAt(float forward)
        {
            float degrees = forward >= 0f
                ? MathF.Min(TipAhead * MathF.Pow(forward / FullSpeed, 0.8f), TipMost)
                : -MathF.Min(TipBack * MathF.Pow(-forward / FullSpeed, 0.8f), 1.4f * TipBack);
            return degrees * Rot.Deg;
        }

        /// <summary>Radians the trunk is banked to the right (negative, to the left) at a sideways speed.</summary>
        public static float BankAt(float right)
        {
            float degrees = MathF.Min(Bank * MathF.Pow(MathF.Abs(right) / FullSpeed, 0.8f), 1.3f * Bank);
            return MathF.Sign(right) * degrees * Rot.Deg;
        }

        public GaitPose Evaluate(float phase)
        {
            phase = Shaping.Wrap01(phase);
            float leg = _body.LegLength;
            float reach = Shaping.Clamp(_profile.AirReach / ReferenceReach, 0f, 1.5f);
            // Two slow drifts a quarter turn apart, so the two sides never move together.
            float drift = MathF.Sin(Tau * phase);
            float counter = MathF.Cos(Tau * phase);

            float pitch = PitchAt(_velocity.Z) * _share;
            float bank = BankAt(_velocity.X) * _share;
            // How much of a traveller it is: 0 hanging in place, 1 at a run in any direction.
            float going = Shaping.Clamp01(MathF.Sqrt(_velocity.X * _velocity.X + _velocity.Z * _velocity.Z) / FullSpeed);
            float ahead = Shaping.Clamp(_velocity.Z / FullSpeed, -1f, 1.5f);

            // Each leg, from its hip in the tipped body: degrees forward of
            // hanging straight (negative trails behind), how much of its
            // length it is drawn out to, how far the feet part (in hip
            // widths) and how the toes point. Then the upper body, degrees.
            float leftSwing, rightSwing, leftLength, rightLength, apart, toes, spread, swing, elbow, arch;
            switch (_moment)
            {
                case FlightMoment.Rising:
                    // The knee comes up no further than a long skirt hangs clear of.
                    leftSwing = -6f;
                    rightSwing = 12f;
                    leftLength = 0.985f;
                    rightLength = 0.93f;
                    apart = 0f;
                    toes = 42f;
                    spread = 0.5f * _profile.AirReach;
                    swing = -14f;
                    elbow = 14f;
                    arch = -5f;
                    break;
                case FlightMoment.Sinking:
                    leftSwing = 8f;
                    rightSwing = 4f;
                    leftLength = 0.92f;
                    rightLength = 0.95f;
                    apart = 0.2f;
                    toes = 18f;
                    spread = 1.3f * _profile.AirReach;
                    swing = 10f;
                    elbow = 32f;
                    arch = 5f;
                    break;
                default:
                    // Hanging: one knee lifted a little. Travelling: both legs
                    // trail, the lifted knee all but straightened.
                    leftSwing = Shaping.Lerp(-3f, -9f, going);
                    rightSwing = Shaping.Lerp(9f, -2f, going);
                    leftLength = Shaping.Lerp(0.975f, 0.99f, going);
                    rightLength = Shaping.Lerp(0.93f, 0.96f, going);
                    apart = 0.05f;
                    toes = Shaping.Lerp(30f, 40f, going);
                    // Swept back going ahead, held out ahead backing away, out to the sides going sideways.
                    swing = ahead >= 0f ? -34f * MathF.Min(ahead, 1.2f) : 22f * -ahead;
                    spread = 0.35f * _profile.AirReach + 14f * MathF.Min(MathF.Abs(_velocity.X) / FullSpeed, 1.2f) + 4f * going;
                    elbow = Shaping.Lerp(20f, 9f, going) + (ahead < 0f ? 22f * -ahead : 0f);
                    arch = 0f;
                    break;
            }

            var standing = Posture.Stand(_profile, _body, 0f, 0f);
            var tip = Rot.Euler(0f, pitch, -bank);

            // Turned about the middle of the trunk, so the hips go back as
            // the head goes forward, and lifted clear of where it stands.
            var pivot = standing.PelvisPosition + new Vector3(0f, 0.3f * leg, 0f);
            float lift = 0.07f * leg + 0.012f * drift;
            var pelvis = pivot + Rot.Apply(tip, standing.PelvisPosition - pivot) + new Vector3(0f, lift, 0f);

            var pose = standing;
            pose.PelvisPosition = pelvis;
            pose.PelvisRotation = tip;
            pose.LeftFoot = Hung(Side.Left, pelvis, tip, leftSwing + 1.5f * drift, leftLength, apart, toes);
            pose.RightFoot = Hung(Side.Right, pelvis, tip, rightSwing - 1.5f * counter, rightLength, apart, toes);

            // The chest goes most of the way with the hips and the head
            // little of it: the back arches and the gaze stays ahead. A
            // tracked upper body (no reach) is left where its wearer has it.
            float upper = MathF.Min(reach, 1f);
            pose.ChestRotation = Rot.Euler(0f, upper * (0.8f * pitch + arch * Rot.Deg), -upper * bank + 0.015f * upper * drift);
            pose.HeadRotation = Rot.Euler(0f, upper * 0.25f * pitch, -upper * 0.4f * bank);

            pose.LeftArm = Arm(spread + 3f * reach * drift, swing * reach + 2.5f * reach * counter, elbow, reach);
            pose.RightArm = Arm(spread - 3f * reach * drift, swing * reach - 2.5f * reach * counter, elbow, reach);
            return pose;
        }

        /// <summary>A foot hanging from its hip in the tipped body, with nothing under it.</summary>
        private FootPose Hung(Side side, Vector3 pelvis, Quaternion tip, float swingDegrees, float length, float apart, float toesDown)
        {
            float swing = swingDegrees * Rot.Deg;
            var hip = new Vector3((int)side * 0.5f * _body.HipWidth, 0f, 0f);
            // The foot is this far out from its hip, and the rest of the leg's span is down and along.
            float across = (int)side * 0.5f * apart * _body.HipWidth;
            float span = length * LegReach.MaxExtension * _body.LegLength;
            float along = MathF.Sqrt(MathF.Max(span * span - across * across, 0f));
            var local = hip + new Vector3(across, -along * MathF.Cos(swing), along * MathF.Sin(swing));
            var ankle = pelvis + Rot.Apply(tip, local);
            return new FootPose
            {
                Ankle = ankle,
                // Positive pitch points the toes down. A foot behind the hip
                // goes on along the line of the leg; one lifted ahead hangs.
                Rotation = tip * Rot.Pitch((toesDown - MathF.Min(swingDegrees, 0f)) * Rot.Deg),
                ToeBend = 0f,
                Contact = FootContact.None,
                ContactPoint = ankle,
                KneeDirection = Rot.Apply(tip, Vector3.UnitZ),
            };
        }

        private ArmPose Arm(float spread, float swing, float elbow, float reach)
        {
            return new ArmPose
            {
                Swing = swing * Rot.Deg,
                Spread = MathF.Max(spread, _profile.ArmSpread) * Rot.Deg,
                ElbowBend = Shaping.Lerp(8f, elbow, MathF.Min(reach, 1f)) * Rot.Deg,
            };
        }
    }
}
