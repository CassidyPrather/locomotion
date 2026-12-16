using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Wirenook.Assets.Editor;
using Tracking = VRC.SDKBase.VRC_AnimatorTrackingControl.TrackingType;

namespace Wirenook.Locomotion.Editor
{
    /// <summary>
    /// Generates the two animator controllers that replace VRChat's default
    /// locomotion: the Base layer, which plays the baked gaits, and the
    /// Additive layer, which leans the body with its own inertia.
    /// </summary>
    internal static class LocomotionControllers
    {
        public const string BaseFile = "Locomotion Base.controller";
        public const string AdditiveFile = "Locomotion Additive.controller";

        // VRChat's built-in parameters. Their names are case-sensitive and
        // VRChat converts each to whatever type the controller declares.
        public const string VelocityX = "VelocityX";
        public const string VelocityY = "VelocityY";
        public const string VelocityZ = "VelocityZ";
        public const string AngularY = "AngularY";
        public const string Upright = "Upright";
        public const string Grounded = "Grounded";
        public const string Seated = "Seated";
        public const string Afk = "AFK";
        public const string VRMode = "VRMode";
        public const string TrackingType = "TrackingType";

        /// <summary>
        /// The switch of the package's flight (<see cref="FlightBuild"/>): a
        /// synced expression parameter, so every playable layer has it. On
        /// an avatar without flight nothing ever sets it.
        /// </summary>
        public const string Flight = FlightBuild.Enabled;

        /// <summary>VelocityY, in m/s, at which a flier is wholly rising or sinking, and inside which it is neither.</summary>
        private const float FlightClimb = 2.5f, FlightLevel = 0.4f;

        /// <summary>
        /// The stepladder's bits (<see cref="StepladderBuild"/>): the wearer
        /// stands above the ground on a play space moved up, the ladder may
        /// come out under them, and they are sitting, on something real.
        /// Synced bools in the avatar's parameters and floats here, where
        /// they choose a motion as well as a state. On an avatar without
        /// the stepladder nothing ever sets them.
        /// </summary>
        public const string Lifted = StepladderBuild.Shown;
        public const string Ladder = StepladderBuild.Auto;
        public const string Sat = StepladderBuild.Sitting;

        /// <summary>
        /// Speed over the ground, in m/s, at which a wearer who is up there
        /// without a ladder starts to fly, and under which they stand again.
        /// </summary>
        private const float LiftedFlightStarts = 0.5f, LiftedFlightEnds = 0.15f;

        // Parameters the controllers compute for themselves. They are not in
        // any expression parameter list, so they are neither synced nor
        // shared between playable layers; each controller that needs one
        // derives it locally, on every client, from the built-ins.
        private const string Prefix = "Wirenook/Locomotion/";
        public const string Cadence = Prefix + "Cadence";
        public const string One = Prefix + "One";
        public const string Clock = Prefix + "Clock";
        public const string LastClock = Prefix + "LastClock";
        public const string FrameTime = Prefix + "FrameTime";
        public const string SmoothX = Prefix + "SmoothX";
        public const string SmoothZ = Prefix + "SmoothZ";
        public const string SmoothTurn = Prefix + "SmoothTurn";
        public const string PushX = Prefix + "PushX";
        public const string PushZ = Prefix + "PushZ";
        public const string Turning = Prefix + "Turning";
        public const string FollowHead = Prefix + "FollowHead";
        public const string FollowHips = Prefix + "FollowHips";

        /// <summary>
        /// The sign of AngularY for a turn to the right: +1 if VRChat
        /// reports a turn to the right (clockwise from above) as positive,
        /// as Unity's own yaw is, and -1 if it reports it as negative.
        /// VRChat documents neither the sign nor the unit; the README says
        /// what is known. Every use of AngularY here goes through this.
        /// </summary>
        public const float AngularYRight = 1f;

        /// <summary>
        /// Which style plays, when a controller holds several: 0 for the
        /// first, 1 for the next. Unlike the others this one is the
        /// wearer's choice, so it is in the avatar's menu and is synced.
        /// </summary>
        public const string Style = Prefix + "Style";

        // VRChat substitutes its own copy for any clip called proxy_* from
        // this folder, so these cost the avatar nothing to reference.
        private const string ProxyFolder =
            "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim";

        // TrackingType 3 is head and hands; 4 and up add hips or feet.
        private const int HeadAndHands = 3;

        // The clock counts seconds from 0 to this and starts over. Short
        // enough that a float still resolves a frame time to a fraction of a percent.
        private const float ClockPeriod = 10f;

        // Past the fastest baked gait the cycle plays faster in proportion,
        // up to this multiple of it.
        private const float FastestCadence = 4f;

        // Widest inputs the smoothing passes through unclipped.
        private const float VelocityRange = 32f;
        private const float TurnRange = 720f;

        public static AnimatorController BuildBase(LocomotionBake bake, string path)
        {
            return BuildBase(new[] { bake }, path);
        }

        /// <summary>
        /// The Base controller for one style, or for several to choose
        /// between with the <see cref="Style"/> parameter. Every style has
        /// the same states; only the motion inside each differs.
        /// </summary>
        public static AnimatorController BuildBase(IReadOnlyList<LocomotionBake> bakes, string path)
        {
            var builder = ControllerBuilder.Rebuild(path);
            builder.Float(VelocityX).Float(VelocityY).Float(VelocityZ).Float(Upright, 1f)
                .Bool(Grounded, true).Bool(Seated).Bool(Afk)
                // VRMode is an integer in VRChat. Declared as a float it can
                // drive a blend tree, which picks the clip set without adding states.
                .Float(VRMode)
                .Float(Lifted).Float(Ladder, 1f).Float(Sat)
                .Float(Cadence, 1f);
            // The same goes for the style: an integer in the menu, a float here.
            if (bakes.Count > 1) builder.Float(Style);
            bool flies = bakes.All(bake => bake.Desktop.Flight != null && bake.Tracked.Flight != null);
            if (flies) builder.Bool(Flight);
            bool turns = bakes.All(bake => bake.Desktop.Turning.Count > 0 && bake.Tracked.Turning.Count > 0);
            // TrackingType is an integer in VRChat; as a float it can choose between blend tree children.
            if (turns) builder.Float(AngularY).Float(TrackingType).Float(One, 1f).Float(Clock).Float(LastClock).Float(FrameTime).Float(Turning);
            var trees = new Trees(builder);

            // One motion for a state: per style, the desktop clips or the
            // tracked ones by VRMode; then, with several styles, the one
            // the Style parameter names. At a whole number a 1D tree plays
            // exactly one child, so the styles never mix.
            // `tracked` is what a headset gets where that is not the same thing made of the
            // tracked clips.
            Motion Choose(string name, Func<ClipSet, string, Motion> make, Func<ClipSet, string, Motion> tracked = null)
            {
                var perStyle = bakes.Select(bake =>
                {
                    string label = name + (bakes.Count > 1 ? " [" + bake.Name + "]" : "");
                    return (Motion)trees.Between(label, VRMode,
                        0f, make(bake.Desktop, label + " (desktop)"),
                        1f, (tracked ?? make)(bake.Tracked, label + " (tracked)"));
                }).ToList();
                return perStyle.Count == 1
                    ? perStyle[0]
                    : builder.Tree(name, Style, perStyle.Select((motion, index) => ((float)index, motion)).ToArray());
            }

            // On the ladder nothing walks. The wearer stands on a step, and what a thumbstick
            // does up there is move the ladder under them: the gait gives way to standing as
            // they are, upright or crouched.
            Motion OffTheLadder(string label, Motion gait, BakedClip standing)
            {
                return trees.Between(label + ", or on a ladder", Lifted, 0f, gait,
                    1f, trees.Between(label + " on a ladder", Ladder, 0f, gait, 1f, Store(builder, standing)));
            }

            var motions = new LocomotionMotions
            {
                Standing = Choose("Standing", (set, label) =>
                    OffTheLadder(label, turns ? TurningGaitTree(builder, trees, set, label, bakes[0].Blend)
                        : GaitTree(builder, trees, set.Idle, set.Moving, label, bakes[0].Blend), set.Idle)),
                // Down low in a headset the wearer is sitting or kneeling on a real floor, and a
                // thumbstick there shifts them a little: they slide as they are. Legs that walked
                // or crawled under them had nothing to do with what theirs were doing. At a desk
                // crouching and lying down are ways of getting about, and keep their gaits.
                Crouching = Choose("Crouching", (set, label) =>
                        OffTheLadder(label, GaitTree(builder, trees, set.CrouchIdle, set.Crouching, label, bakes[0].Blend), set.CrouchIdle),
                    (set, label) => Store(builder, set.CrouchIdle)),
                Prone = bakes[0].Desktop.Prone != null ? Choose("Prone", (set, label) => Store(builder, set.Prone))
                    : bakes[0].ProneLiesStill ? Proxy("low_crawl_still")
                    : trees.Between("Prone", VRMode, 0f, ProneTree(trees), 1f, Proxy("low_crawl_still")),
                Still = Choose("Standing still", (set, label) => Store(builder, set.Lean.Neutral)),
                Rising = Choose("Rising", (set, label) => Store(builder, set.Rising)),
                Falling = Choose("Falling", (set, label) => Store(builder, set.Falling)),
                Plunging = Choose("Plunging", (set, label) => Store(builder, set.Plunging)),
                SoftLanding = Choose("Landing", (set, label) => Store(builder, set.SoftLanding)),
                HardLanding = Choose("Hard landing", (set, label) => Store(builder, set.HardLanding)),
                Flying = flies ? Choose("Flying", (set, label) => FlightTree(builder, trees, set.Flight, label, bakes[0].Blend)) : null,
            };

            BuildLocomotionLayer(builder, motions);
            // Every style is baked at the same velocities, so one cadence serves them all.
            // Without the layer the parameter stays at the 1 it is declared with.
            if (bakes[0].ScaleCadence) builder.Layer("Cadence").State("Cadence", CadenceTree(builder, trees, bakes[0].Desktop));
            if (turns)
            {
                // The feet follow the turn as the body does, a little behind it: a turn rate
                // smoothed as the Additive controller smooths it, in this controller's own
                // copy, since parameters a controller works out are its alone.
                AddClock(builder);
                builder.Layer("Turning").State("Turning", trees.Sum("Turning", One,
                    FrameTimer(builder, trees).Append(Smooth(builder, trees, "turn", AngularY, Turning, TurnRange,
                        bakes[0].Profile.InertiaTime)).ToArray()));
            }

            builder.Save();
            return builder.Controller;
        }

        private const string DefaultController =
            "Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/Controllers/vrc_AvatarV3LocomotionLayer.controller";

        /// <summary>
        /// A Base controller for an avatar that keeps VRChat's own
        /// locomotion and flies: the default state machine playing the
        /// default's own motions (the very assets the SDK's default
        /// controller plays, taken from it state by state), with the one
        /// state added that flying is.
        /// </summary>
        public static AnimatorController BuildDefaultWithFlight(FlightClips desktop, FlightClips tracked, string path)
        {
            var sdk = AssetDatabase.LoadAssetAtPath<AnimatorController>(DefaultController);
            if (sdk == null)
            {
                throw new InvalidOperationException(
                    "The VRChat Avatars SDK's default locomotion controller " + DefaultController + " is missing; reinstall com.vrchat.avatars.");
            }

            var theirs = new Dictionary<string, Motion>();
            void Collect(AnimatorStateMachine machine)
            {
                foreach (var state in machine.states) theirs[state.state.name] = state.state.motion;
                foreach (var child in machine.stateMachines) Collect(child.stateMachine);
            }

            Collect(sdk.layers[0].stateMachine);
            Motion Theirs(string state)
            {
                if (theirs.TryGetValue(state, out var motion) && motion != null) return motion;
                throw new InvalidOperationException(
                    "The SDK's default locomotion controller has no motion in a state called '" + state +
                    "'; it has changed, and this has to be changed to match.");
            }

            var builder = ControllerBuilder.Rebuild(path);
            builder.Float(VelocityX).Float(VelocityY).Float(VelocityZ).Float(Upright, 1f)
                .Bool(Grounded, true).Bool(Seated).Bool(Afk).Float(VRMode).Float(Cadence, 1f).Bool(Flight)
                .Float(Lifted).Float(Ladder, 1f).Float(Sat);
            var trees = new Trees(builder);
            var blend = BlendTreeType.FreeformDirectional2D;
            BuildLocomotionLayer(builder, new LocomotionMotions
            {
                Standing = Theirs("Standing"),
                Crouching = Theirs("Crouching"),
                Prone = Theirs("Prone"),
                Still = Theirs("RestoreTracking"),
                Rising = Theirs("SmallHop"),
                Falling = Theirs("Short Fall"),
                Plunging = Theirs("LongFall"),
                SoftLanding = Theirs("QuickLand"),
                HardLanding = Theirs("HardLand"),
                Flying = trees.Between("Flying", VRMode,
                    0f, FlightTree(builder, trees, desktop, "Flying (desktop)", blend),
                    1f, FlightTree(builder, trees, tracked, "Flying (tracked)", blend)),
            });
            builder.Save();
            return builder.Controller;
        }

        /// <summary>What each state of the locomotion layer plays.</summary>
        private sealed class LocomotionMotions
        {
            public Motion Standing;
            public Motion Crouching;
            public Motion Prone;
            public Motion Still;
            public Motion Rising;
            public Motion Falling;
            public Motion Plunging;
            public Motion SoftLanding;
            public Motion HardLanding;

            /// <summary>Null for a set that does not fly.</summary>
            public Motion Flying;
        }

        public static AnimatorController BuildAdditive(LocomotionBake bake, string path)
        {
            var builder = ControllerBuilder.Rebuild(path);
            builder.Float(VelocityX).Float(VelocityZ).Float(AngularY).Int(VRMode).Int(TrackingType)
                .Float(One, 1f).Float(Clock).Float(LastClock).Float(FrameTime)
                .Float(SmoothX).Float(SmoothZ).Float(SmoothTurn).Float(PushX).Float(PushZ)
                .Float(FollowHead).Float(FollowHips);
            var trees = new Trees(builder);

            AddClock(builder);
            builder.Layer("Inertia").State("Inertia", InertiaTree(builder, trees, bake.Profile));

            var desktop = LeanClips(builder, bake.Desktop.Lean);
            var tracked = LeanClips(builder, bake.Tracked.Lean);
            var profile = bake.Profile;

            // Lean into acceleration: the difference between where the
            // velocity is and where the smoothed copy has got to.
            float fullPush = profile.MaxLean / Mathf.Max(profile.AccelerationLean, 0.01f);
            BlendTree Lean(string name, Dictionary<string, AnimationClip> clips) => trees.Blend2D(name,
                BlendTreeType.SimpleDirectional2D, PushX, PushZ, new[]
                {
                    new TreeChild(clips["neutral"], 0f, 0f),
                    new TreeChild(clips["forward"], 0f, fullPush),
                    new TreeChild(clips["back"], 0f, -fullPush),
                    new TreeChild(clips["right"], fullPush, 0f),
                    new TreeChild(clips["left"], -fullPush, 0f),
                });

            // Bank into turns: proportional to turn rate times forward speed,
            // which is what the corners of this grid interpolate to.
            BlendTree Bank(string name, Dictionary<string, AnimationClip> clips) => trees.Blend2D(name,
                BlendTreeType.FreeformCartesian2D, SmoothTurn, SmoothZ, new[]
                {
                    new TreeChild(clips["neutral"], -profile.TurnBankRate, 0f),
                    new TreeChild(clips["neutral"], 0f, 0f),
                    new TreeChild(clips["neutral"], profile.TurnBankRate, 0f),
                    new TreeChild(clips["bank left"], -profile.TurnBankRate, profile.TurnBankSpeed),
                    new TreeChild(clips["neutral"], 0f, profile.TurnBankSpeed),
                    new TreeChild(clips["bank right"], profile.TurnBankRate, profile.TurnBankSpeed),
                });

            BuildAudienceLayer(builder, "Lean", Lean("Lean (desktop)", desktop), Lean("Lean (tracked)", tracked),
                desktop["neutral"]);
            BuildAudienceLayer(builder, "Bank", Bank("Bank (desktop)", desktop), Bank("Bank (tracked)", tracked),
                desktop["neutral"]);

            // The follow-through: the head turns into a turn first, the chest after it, and
            // the hips come round last, trailing. Each part has its own copy of the turn rate,
            // smoothed over its own time, and turns in proportion to it; a turn that starts
            // starts at the head, and one that stops ends at the hips.
            BlendTree Follow(string name, string parameter, Dictionary<string, AnimationClip> clips, string part) =>
                builder.Tree(name, parameter,
                    (-profile.TurnBankRate, AngularYRight > 0f ? clips[part + " left"] : clips[part + " right"]),
                    (0f, clips["neutral"]),
                    (profile.TurnBankRate, AngularYRight > 0f ? clips[part + " right"] : clips[part + " left"]));
            foreach (var (part, parameter) in new[] { ("head", FollowHead), ("chest", SmoothTurn), ("hips", FollowHips) })
            {
                string layer = "Follow " + part;
                BuildAudienceLayer(builder, char.ToUpperInvariant(layer[0]) + layer.Substring(1),
                    Follow(layer + " (desktop)", parameter, desktop, part), Follow(layer + " (tracked)", parameter, tracked, part),
                    desktop["neutral"]);
            }

            builder.Save();
            return builder.Controller;
        }

        /// <summary>
        /// An Additive controller for a set that does not lean: nothing,
        /// or one small loop laid over standing still at a desktop, where
        /// no tracking would hide it. It replaces VRChat's own additive
        /// layer, which breathes.
        /// </summary>
        public static AnimatorController BuildFidgetAdditive(BakedClip neutral, BakedClip fidget, string path)
        {
            var builder = ControllerBuilder.Rebuild(path);
            builder.Float(VelocityX).Float(VelocityZ).Float(Upright, 1f).Bool(Grounded, true).Bool(Seated).Int(VRMode);
            // A controller's first layer cannot be additive, so one that does nothing comes first:
            // what the Additive playable layer then lays over the Base one is the difference alone.
            builder.Layer("Rest").State("Rest");
            var layer = builder.Layer("Fidget", 1f, null, AnimatorLayerBlendingMode.Additive);
            var reference = Store(builder, neutral);
            var still = layer.State("Still", reference);
            if (fidget != null)
            {
                // Slower than anything a thumbstick holds on purpose.
                const float moving = 0.05f;
                const float fade = 0.1f;
                var fidgeting = layer.State("Fidgeting", Store(builder, fidget, reference));
                still.To(fidgeting).Fade(fade).Equal(VRMode, 0).IfTrue(Grounded).IfFalse(Seated).Greater(Upright, 0.7f)
                    .Less(VelocityX, moving).Greater(VelocityX, -moving).Less(VelocityZ, moving).Greater(VelocityZ, -moving);
                fidgeting.To(still).Fade(fade).Equal(VRMode, 1).Or().IfFalse(Grounded).Or().IfTrue(Seated).Or()
                    .Less(Upright, 0.7f).Or().Greater(VelocityX, moving).Or().Less(VelocityX, -moving).Or()
                    .Greater(VelocityZ, moving).Or().Less(VelocityZ, -moving);
            }

            builder.Save();
            return builder.Controller;
        }

        // ---- Base ---------------------------------------------------------

        /// <summary>
        /// A blend tree of gaits, standing or crouched: an idle in the
        /// middle and every baked gait at the velocity it was baked for, on
        /// VRChat's own velocity parameters.
        /// </summary>
        private static BlendTree GaitTree(ControllerBuilder builder, Trees trees, BakedClip idle, List<MovingClip> gaits,
            string name, BlendTreeType blend)
        {
            var children = new List<TreeChild> { new TreeChild(Store(builder, idle), 0f, 0f) };
            foreach (var moving in gaits)
            {
                var clip = Store(builder, moving.Clip);
                children.Add(new TreeChild(clip, moving.Velocity.x, moving.Velocity.y));
                if (moving.Velocity.x > 0f)
                {
                    children.Add(new TreeChild(clip, -moving.Velocity.x, moving.Velocity.y, mirrored: true));
                }
            }

            return trees.Blend2D(name, blend, VelocityX, VelocityZ, children);
        }

        /// <summary>
        /// The standing gait tree, turning: the gaits going straight, those
        /// turning right with the forward gaits swapped for their turning
        /// copies (and the idle for turning on the spot, where the set has
        /// one), and the same mirrored to turn left, chosen between by the
        /// smoothed turn rate. With hips or feet tracked VRChat's AngularY
        /// is not to be trusted: it is only updated while a thumbstick moves
        /// the wearer and holds whatever it last read in between, so those
        /// wearers walk straight whichever way they are turned.
        /// </summary>
        private static Motion TurningGaitTree(ControllerBuilder builder, Trees trees, ClipSet set, string name, BlendTreeType blend)
        {
            var straight = GaitTree(builder, trees, set.Idle, set.Moving, name, blend);

            // Going ahead at a speed with no turning copy, the turning tree has
            // nothing at all: it is between the copies on either side.
            var ahead = set.Moving.Where(moving => moving.Velocity.x == 0f && moving.Velocity.y > 0f);
            var turningRight = set.Turning
                .Concat(set.Moving.Except(ahead))
                .ToList();
            var right = new List<TreeChild> { new TreeChild(Store(builder, set.TurningIdle ?? set.Idle), 0f, 0f) };
            foreach (var moving in turningRight)
            {
                var clip = Store(builder, moving.Clip);
                right.Add(new TreeChild(clip, moving.Velocity.x, moving.Velocity.y));
                if (moving.Velocity.x > 0f) right.Add(new TreeChild(clip, -moving.Velocity.x, moving.Velocity.y, mirrored: true));
            }

            // Turning left is turning right in a mirror, which plays half a cycle later.
            var left = right.Select(child => new TreeChild(child.Motion, -child.Position.x, child.Position.y, child.TimeScale,
                !child.Mirrored)).ToList();

            var toTheRight = trees.Blend2D(name + " turning right", blend, VelocityX, VelocityZ, right);
            var toTheLeft = trees.Blend2D(name + " turning left", blend, VelocityX, VelocityZ, left);
            var turning = builder.Tree(name + " turning", Turning,
                (-LocomotionBake.TurnRate, AngularYRight > 0f ? toTheLeft : toTheRight),
                (0f, straight),
                (LocomotionBake.TurnRate, AngularYRight > 0f ? toTheRight : toTheLeft));
            return trees.Between(name + ", or with a body tracked", TrackingType, HeadAndHands, turning, HeadAndHands + 1, straight);
        }

        /// <summary>
        /// What a flier plays: over its velocity across the ground, a
        /// shape for hanging in place and one for each way of travelling;
        /// and over its velocity up and down, those in the middle with
        /// rising above them and sinking below.
        /// </summary>
        private static BlendTree FlightTree(ControllerBuilder builder, Trees trees, FlightClips flight, string name, BlendTreeType blend)
        {
            var level = GaitTree(builder, trees, flight.Hover, flight.Moving, name + " level", blend);
            return builder.Tree(name, VelocityY,
                (-FlightClimb, Store(builder, flight.Sinking)), (-FlightLevel, level),
                (FlightLevel, level), (FlightClimb, Store(builder, flight.Rising)));
        }

        /// <summary>
        /// A playback-speed multiplier: 1 inside the fastest baked speeds,
        /// rising in proportion to speed beyond them. A blend tree cannot
        /// extrapolate, so without this a world that moves players faster
        /// than the fastest clip would slide the feet; with it the fastest
        /// clip's cadence rises to keep up.
        ///
        /// The tree is a grid over velocity with the multiplier at each
        /// corner, which a Cartesian blend interpolates linearly along the
        /// grid lines: exact for travel straight ahead, back or sideways, an
        /// overestimate of up to a third on fast diagonals.
        /// </summary>
        private static BlendTree CadenceTree(ControllerBuilder builder, Trees trees, ClipSet set)
        {
            float ahead = set.Moving.Max(moving => moving.Velocity.y);
            float behind = -set.Moving.Min(moving => moving.Velocity.y);
            float sideways = set.Moving.Max(moving => moving.Velocity.x);
            var normal = builder.Clip("cadence x1", clip => clip.Parameter(Cadence, 1f));
            var fastest = builder.Clip("cadence x" + FastestCadence, clip => clip.Parameter(Cadence, FastestCadence));

            float[] across = { -FastestCadence * sideways, -sideways, 0f, sideways, FastestCadence * sideways };
            float[] along = { -FastestCadence * behind, -behind, 0f, ahead, FastestCadence * ahead };
            var children = new List<TreeChild>();
            for (int x = 0; x < across.Length; x++)
            {
                for (int z = 0; z < along.Length; z++)
                {
                    bool beyond = x == 0 || x == across.Length - 1 || z == 0 || z == along.Length - 1;
                    children.Add(new TreeChild(beyond ? fastest : normal, across[x], along[z]));
                }
            }

            return trees.Blend2D("Cadence", BlendTreeType.FreeformCartesian2D, VelocityX, VelocityZ, children);
        }

        /// <summary>
        /// The state machine of VRChat's default locomotion controller, with
        /// the same states, thresholds and timings, playing the generated
        /// motions. Its jump-and-fall sub-machine is flattened into the
        /// layer; an exit from it there is a transition to Standing here.
        ///
        /// The default plays one clip for a hop and a short fall alike. Here
        /// going up and coming down are different shapes, and each landing
        /// is a clip that ends, which is what the way out of it waits for.
        /// </summary>
        private static void BuildLocomotionLayer(ControllerBuilder builder, LocomotionMotions motions)
        {
            var layer = builder.Layer("Locomotion");
            var standing = layer.State("Standing", motions.Standing);
            standing.State.speedParameterActive = true;
            standing.State.speedParameter = Cadence;
            var crouching = layer.State("Crouching", motions.Crouching);
            var prone = layer.State("Prone", motions.Prone);

            var smallHop = layer.State("SmallHop", motions.Rising);
            var shortFall = layer.State("Short Fall", motions.Falling);
            var longFall = layer.State("LongFall", motions.Plunging);
            var quickLand = layer.State("QuickLand", motions.SoftLanding);
            var hardLand = layer.State("HardLand", motions.HardLanding);
            var restoreTracking = layer.State("RestoreTracking", motions.Still);
            var restoreToHop = layer.State("RestoreToHop", motions.Rising);

            // What the default controller hands to animation while airborne,
            // and gives back on the way out. Standing, crouching and prone
            // never touch tracking: the avatar's Force Locomotion Animations
            // option decides whether the gaits play in full-body tracking.
            //
            // All but the head, which the default hands over too for a long
            // fall and for both landings. A headset's view stays where the
            // wearer's head is whatever the avatar's head does, so a head
            // that goes where a clip puts it leaves the view behind, inside
            // the neck and chest: for the second after every drop off a
            // kerb, and worst looking down, which is where one looks to land.
            Track(smallHop, Tracking.Tracking, Tracking.Tracking, Tracking.Tracking);
            Track(shortFall, Tracking.Tracking, Tracking.Tracking, Tracking.Animation);
            Track(longFall, Tracking.Tracking, Tracking.Animation, Tracking.Animation);
            Track(quickLand, Tracking.Tracking, Tracking.NoChange, Tracking.Animation);
            Track(hardLand, Tracking.Tracking, Tracking.NoChange, Tracking.Animation);
            Track(restoreTracking, Tracking.Tracking, Tracking.Tracking, Tracking.Tracking);
            Track(restoreToHop, Tracking.Tracking, Tracking.Tracking, Tracking.Tracking);

            // Flying is one state, whatever the wearer is doing in it: with
            // flight on they stand on something of their own, which goes up
            // with a jump and gives way under a crouch, and none of that is
            // a hop, a fall or a landing. Its ways in come before every
            // other way out of a state, so they are the ones taken; and it
            // gives tracking back, for the ones that come from a fall.
            if (motions.Flying != null)
            {
                var flying = layer.State("Flying", motions.Flying);
                Track(flying, Tracking.Tracking, Tracking.Tracking, Tracking.Tracking);
                foreach (var from in new[] { standing, crouching, prone, smallHop, shortFall, restoreToHop })
                    from.To(flying).Fade(0.3f).IfTrue(Flight).IfFalse(Seated).IfFalse(Afk);

                // Up on a play space with no ladder under them, a wearer who travels is not
                // walking on anything: they fly for as long as they keep going, and stand in
                // the air again when they stop.
                foreach (var from in new[] { standing, crouching })
                {
                    TransitionBuilder Aloft() => from.To(flying).Fade(0.3f)
                        .Greater(Lifted, 0.5f).Less(Ladder, 0.5f).Less(Sat, 0.5f).IfFalse(Seated).IfFalse(Afk);
                    Aloft().Greater(VelocityX, LiftedFlightStarts);
                    Aloft().Less(VelocityX, -LiftedFlightStarts);
                    Aloft().Greater(VelocityZ, LiftedFlightStarts);
                    Aloft().Less(VelocityZ, -LiftedFlightStarts);
                }

                flying.To(standing).Fade(0.3f).IfTrue(Seated).Or().IfTrue(Afk)
                    .Or().IfFalse(Flight).Less(Lifted, 0.5f)
                    .Or().IfFalse(Flight).Greater(Ladder, 0.5f)
                    .Or().IfFalse(Flight).Greater(Sat, 0.5f)
                    .Or().IfFalse(Flight).Less(VelocityX, LiftedFlightEnds).Greater(VelocityX, -LiftedFlightEnds)
                        .Less(VelocityZ, LiftedFlightEnds).Greater(VelocityZ, -LiftedFlightEnds);
            }

            // Sitting on something real, as trackers on the hips and feet say (the stepladder's
            // watch): the legs are the wearer's own until a thumbstick moves them, when VRChat
            // gives the legs to this layer. They are given a seat's pose to slide in, not a walk.
            var sitting = layer.State("Sitting", Proxy("sit"));
            foreach (var from in new[] { standing, crouching, prone })
                from.To(sitting).Fade(0.25f).Greater(Sat, 0.5f).IfFalse(Seated).IfFalse(Afk);
            sitting.To(standing).Fade(0.25f).Less(Sat, 0.5f).Or().IfTrue(Seated).Or().IfTrue(Afk);

            standing.To(crouching).Fade(0.5f).Less(Upright, 0.68f);
            crouching.To(standing).Fade(0.2f).Greater(Upright, 0.7f);
            crouching.To(prone).Fade(0.5f).Less(Upright, 0.41f);
            prone.To(crouching).Fade(0.5f).Greater(Upright, 0.43f);

            standing.To(smallHop).Fade(0.1f)
                .IfFalse(Grounded).Greater(VelocityY, -2.001f).IfFalse(Seated).IfFalse(Afk);
            standing.To(shortFall).Fade(0.1f)
                .IfFalse(Grounded).Greater(VelocityY, -4f).Less(VelocityY, -2f).IfFalse(Seated).IfFalse(Afk);
            standing.To(longFall).Fade(0.2f)
                .IfFalse(Grounded).Less(VelocityY, -20f).IfFalse(Seated).IfFalse(Afk);

            smallHop.To(standing).Fade(0.25f).IfTrue(Grounded).Or().IfTrue(Seated).Or().IfTrue(Afk);
            smallHop.To(shortFall).Less(VelocityY, -2f);

            shortFall.To(restoreTracking).Fade(0.1f).IfTrue(Seated).Or().IfTrue(Afk);
            shortFall.To(longFall).Less(VelocityY, -20f);
            shortFall.To(restoreToHop).Greater(VelocityY, 0.01f);
            shortFall.To(quickLand).Fade(0.1f).IfTrue(Grounded);

            longFall.To(hardLand).IfTrue(Grounded);
            longFall.To(shortFall).Greater(VelocityY, -20f);
            longFall.To(restoreTracking).Fade(0.1f).IfTrue(Afk).Or().IfTrue(Seated);

            hardLand.To(restoreTracking).Fade(0.2f).AfterTime(0.6f);
            quickLand.To(restoreTracking).Fade(0.1f).AfterTime(1f);
            // The default leaves this state by an exit time of zero, which
            // works because its clip has no length. A clip with a length
            // would have passed any exit time while the state was still
            // fading in, and then hold a still pose for a whole loop. So the
            // way out is a condition that is always true.
            restoreTracking.To(standing).Fade(0.25f).IfTrue(Grounded).Or().IfFalse(Grounded);

            restoreToHop.To(shortFall).Less(VelocityY, -2f);
            restoreToHop.To(standing).Fade(0.25f).IfTrue(Afk).Or().IfTrue(Seated).Or().IfTrue(Grounded);
        }

        private static void Track(StateBuilder state, Tracking head, Tracking hands, Tracking hipAndFeet)
        {
            state.Behaviour<VRCAnimatorTrackingControl>(control =>
            {
                control.trackingHead = head;
                control.trackingLeftHand = hands;
                control.trackingRightHand = hands;
                control.trackingHip = hipAndFeet;
                control.trackingLeftFoot = hipAndFeet;
                control.trackingRightFoot = hipAndFeet;
            });
        }

        // Lying down is not a gait, and the model has nothing to say about
        // it: prone is VRChat's own tree, rebuilt child for child.
        private static BlendTree ProneTree(Trees trees)
        {
            var forward = Proxy("low_crawl_forward");
            var right = Proxy("low_crawl_right");
            return trees.Blend2D("Prone", BlendTreeType.FreeformDirectional2D, VelocityX, VelocityZ, new[]
            {
                new TreeChild(Proxy("low_crawl_still"), 0f, 0f),
                new TreeChild(forward, 0f, 0.1f, 0.5f),
                new TreeChild(forward, 0f, 1f, 2f),
                new TreeChild(forward, 0f, -0.1f, -0.5f, mirrored: true),
                new TreeChild(forward, 0f, -1f, -2f, mirrored: true),
                new TreeChild(right, 0.1f, 0f, 0.5f),
                new TreeChild(right, -0.1f, 0f, 0.5f, mirrored: true),
                new TreeChild(right, 1f, 0f, 2f),
                new TreeChild(right, -1f, 0f, 2f, mirrored: true),
            });
        }

        private static AnimationClip Proxy(string name)
        {
            string path = ProxyFolder + "/proxy_" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                throw new InvalidOperationException(
                    "The VRChat Avatars SDK's sample animation " + path + " is missing; reinstall com.vrchat.avatars.");
            }

            return clip;
        }

        private static AnimationClip Store(ControllerBuilder builder, BakedClip baked, AnimationClip additiveReference = null)
        {
            return builder.Clip(baked.Name, clip => baked.WriteTo(clip.Clip, additiveReference));
        }

        // ---- Additive -----------------------------------------------------

        /// <summary>
        /// One blend tree that keeps the controller's derived parameters up to
        /// date, each frame, using nothing but animation: a clip can animate
        /// an animator parameter, and a blend tree reads parameters as they
        /// were at the end of the previous frame. Blending "the raw value"
        /// with "my own previous value" therefore moves a parameter part of
        /// the way toward its target every frame, which is a low-pass filter.
        ///
        /// The share taken per frame decides the filter's time constant, and
        /// a fixed share would make that constant depend on frame rate (three
        /// times longer at 30 fps than at 90). So the tree first measures the
        /// frame time, as the difference between the clock parameter and the
        /// copy of it made one frame earlier, and takes
        /// frameTime / timeConstant of the way. That is one Euler step of the
        /// filter's differential equation: the time constant holds to first
        /// order at any frame rate, the share is capped at 1 when a frame is
        /// longer than the time constant, and the one frame in which the
        /// clock wraps reads as negative, clamps to zero and simply holds.
        /// </summary>
        private static BlendTree InertiaTree(ControllerBuilder builder, Trees trees, GaitProfile profile)
        {
            // Children of a direct tree at full weight add up, so two copies
            // into one parameter, one of them negated, make a difference.
            return trees.Sum("Inertia", One, FrameTimer(builder, trees).Concat(new Motion[]
            {
                Smooth(builder, trees, "sideways", VelocityX, SmoothX, VelocityRange, profile.InertiaTime),
                Smooth(builder, trees, "forward", VelocityZ, SmoothZ, VelocityRange, profile.InertiaTime),
                Smooth(builder, trees, "turn", AngularY, SmoothTurn, TurnRange, profile.InertiaTime),
                Smooth(builder, trees, "turn of the head", AngularY, FollowHead, TurnRange, profile.HeadFollowTime),
                Smooth(builder, trees, "turn of the hips", AngularY, FollowHips, TurnRange, profile.HipsFollowTime),
                Copy(builder, trees, "push sideways: velocity", VelocityX, PushX, -VelocityRange, VelocityRange),
                Copy(builder, trees, "push sideways: minus smoothed", SmoothX, PushX, -VelocityRange, VelocityRange, -1f),
                Copy(builder, trees, "push forward: velocity", VelocityZ, PushZ, -VelocityRange, VelocityRange),
                Copy(builder, trees, "push forward: minus smoothed", SmoothZ, PushZ, -VelocityRange, VelocityRange, -1f),
            }).ToArray());
        }

        /// <summary>
        /// The clock the frame time is measured with. A clip alone in a
        /// state plays in real time, which a clip inside a direct blend tree
        /// does not: such a tree runs its children slower by the sum of their weights.
        /// </summary>
        private static void AddClock(ControllerBuilder builder)
        {
            builder.Layer("Clock").State("Clock", builder.Clip("clock", clip => clip
                .Parameter(Clock, AnimationCurve.Linear(0f, 0f, ClockPeriod, ClockPeriod)).Loop()));
        }

        /// <summary>The frame time, as the clock less the copy of it made a frame ago; children for a direct tree.</summary>
        private static IEnumerable<Motion> FrameTimer(ControllerBuilder builder, Trees trees)
        {
            yield return Copy(builder, trees, "remember clock", Clock, LastClock, 0f, ClockPeriod);
            yield return Copy(builder, trees, "frame time: clock", Clock, FrameTime, 0f, ClockPeriod);
            yield return Copy(builder, trees, "frame time: minus last clock", LastClock, FrameTime, 0f, ClockPeriod, -1f);
        }

        private static AnimationClip Hold(ControllerBuilder builder, string parameter, float value) => builder.Clip(
            parameter.Substring(Prefix.Length) + " = " + value, clip => clip.Parameter(parameter, value));

        /// <summary>
        /// Copies one parameter into another, optionally negated: a 1D tree
        /// is the identity function when its two ends write their own thresholds.
        /// </summary>
        private static BlendTree Copy(ControllerBuilder builder, Trees trees, string name, string from, string to,
            float low, float high, float sign = 1f) =>
            trees.Between(name, from, low, Hold(builder, to, sign * low), high, Hold(builder, to, sign * high));

        /// <summary>A parameter that follows another with a time constant, in seconds (see <see cref="InertiaTree"/>).</summary>
        private static BlendTree Smooth(ControllerBuilder builder, Trees trees, string name, string raw, string smoothed,
            float range, float time) => trees.Between(
            "smooth " + name, FrameTime,
            0f, Copy(builder, trees, "keep " + name, smoothed, smoothed, -range, range),
            time, Copy(builder, trees, "follow " + name, raw, smoothed, -range, range));

        private static Dictionary<string, AnimationClip> LeanClips(ControllerBuilder builder, LeanClips lean)
        {
            // An additive layer applies each clip's difference from its
            // reference pose. Without one, a clip is compared with its own
            // first frame, and a held pose differs from itself by nothing.
            var neutral = Store(builder, lean.Neutral);
            return new Dictionary<string, AnimationClip>
            {
                ["neutral"] = neutral,
                ["forward"] = Store(builder, lean.Forward, neutral),
                ["back"] = Store(builder, lean.Back, neutral),
                ["left"] = Store(builder, lean.Left, neutral),
                ["right"] = Store(builder, lean.Right, neutral),
                ["bank left"] = Store(builder, lean.BankLeft, neutral),
                ["bank right"] = Store(builder, lean.BankRight, neutral),
                ["head right"] = Store(builder, lean.FollowHead, neutral),
                ["head left"] = Mirrored(builder, lean.FollowHead, neutral),
                ["chest right"] = Store(builder, lean.FollowChest, neutral),
                ["chest left"] = Mirrored(builder, lean.FollowChest, neutral),
                ["hips right"] = Store(builder, lean.FollowHips, neutral),
                ["hips left"] = Mirrored(builder, lean.FollowHips, neutral),
            };
        }

        /// <summary>
        /// A held pose turned the other way. A 1D tree cannot mirror a
        /// child, so this is a clip of its own, set to play mirrored: the
        /// pose a muscle at a time, which for a pose with both feet down and
        /// the body turned about the vertical is the same pose turned the other way.
        /// </summary>
        private static AnimationClip Mirrored(ControllerBuilder builder, BakedClip baked, AnimationClip additiveReference)
        {
            return builder.Clip(baked.Name + " (mirrored)", clip =>
            {
                baked.WriteTo(clip.Clip, additiveReference);
                var settings = AnimationUtility.GetAnimationClipSettings(clip.Clip);
                settings.mirror = true;
                AnimationUtility.SetAnimationClipSettings(clip.Clip, settings);
            });
        }

        /// <summary>
        /// An additive layer with one state per audience. Desktop players get
        /// the whole lean. With head and hands tracked it is cut down to what
        /// the spine can absorb. With hips or feet tracked there is none: the
        /// player's own body is doing the leaning.
        /// </summary>
        private static void BuildAudienceLayer(ControllerBuilder builder, string name, Motion desktopMotion,
            Motion trackedMotion, Motion still)
        {
            var layer = builder.Layer(name, 1f, null, AnimatorLayerBlendingMode.Additive);
            var desktop = layer.State("Desktop", desktopMotion);
            var tracked = layer.State("Head and hands tracked", trackedMotion);
            var fullBody = layer.State("Body tracked", still);

            // TrackingType passes through 0 to 2 while an avatar loads; those
            // values match no condition here, so the layer stays where it is.
            const float fade = 0.25f;
            desktop.To(tracked).Fade(fade).Equal(VRMode, 1).Equal(TrackingType, HeadAndHands);
            desktop.To(fullBody).Fade(fade).Equal(VRMode, 1).Greater(TrackingType, HeadAndHands);
            tracked.To(desktop).Fade(fade).Equal(VRMode, 0);
            tracked.To(fullBody).Fade(fade).Equal(VRMode, 1).Greater(TrackingType, HeadAndHands);
            fullBody.To(desktop).Fade(fade).Equal(VRMode, 0);
            fullBody.To(tracked).Fade(fade).Equal(VRMode, 1).Equal(TrackingType, HeadAndHands);
        }
    }
}
