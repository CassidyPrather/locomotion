using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDKBase;
using Wirenook.Assets.Editor;

namespace Wirenook.Locomotion.Editor
{
    /// <summary>
    /// Generates the dash: bursts of speed for crossing a world quickly,
    /// made with the same collider trick as <see cref="FlightBuild"/>.
    ///
    /// VRChat gives an avatar no way to change how fast its wearer walks.
    /// What an avatar can do is hold a solid collider, and the wearer's own
    /// player capsule is pushed out of any solid collider that moves into
    /// it, as it is lifted by the flight platform. A dash is a tall capsule
    /// collider ("the wall") that appears just behind the wearer, latched in
    /// the world, and sweeps forward along the way they are moving at a set
    /// speed for a fraction of a second, carrying them in front of it. The
    /// wall's speed is set by the animation clock, not by the frame rate,
    /// and a wearer already moving faster than it is never touched.
    ///
    /// Every dash ends by itself, so nothing can keep pushing on its own:
    ///
    ///   jump     with "Dash on jump" switched on, a jump while moving dashes
    ///            the way the wearer is moving; the next needs the ground
    ///            first.
    ///   hold     "Hold to dash" in the menu dashes again and again while it
    ///            is held, the way the wearer is moving or forward from a
    ///            standstill, and stops the moment it is let go.
    ///   speed    a dial for how fast the wall moves.
    ///
    /// Crouching, sitting, or switching both off ends a dash at once.
    ///
    /// The direction and the wall's frame are both taken at the moment a
    /// dash starts (a parameter driver copies VelocityX and VelocityZ; a
    /// parent constraint freezes in the world), so turning during a dash
    /// cannot swing the wall into the wearer from the side.
    ///
    /// Nothing is synced. Everyone else's copy of the avatar never leaves
    /// its rest state and its collider is never on, so the trick cannot
    /// touch another player; the wearer's own client has no other player's
    /// capsule to push. It may shove a loose pickup that is in its way.
    ///
    /// This rests on a bug: VRChat has said avatar colliders moving players
    /// will be fixed one day (feedback.vrchat.com, "Build 772: fix flying
    /// colliders"). When that happens the dash simply stops doing anything.
    /// </summary>
    public static class DashBuild
    {
        public const string Package = "Packages/net.wirenook.locomotion";
        public const string Prefab = Package + "/Prefabs/Wirenook Dash.prefab";
        private const string Controller = Package + "/Generated/dash-fx.controller";

        public const string OnJump = "WN/Dash";
        public const string Hold = "WN/Dash/Hold";
        public const string Speed = "WN/Dash/Speed";
        private const string AimX = "WN/Dash/X";
        private const string AimZ = "WN/Dash/Z";

        /// <summary>The wall's speed, in m/s, at either end of the dial. VRChat runs at 4.</summary>
        public const float SlowestSpeed = 6f;
        public const float FastestSpeed = 24f;
        private const float DefaultSpeed = 0.25f;

        /// <summary>How long one dash lasts.</summary>
        public const float Seconds = 0.4f;

        /// <summary>
        /// VRChat's player capsule is about this wide whatever the avatar's
        /// size; the wall starts this far plus its own radius behind the
        /// wearer, so it begins touching straight away. A wider capsule
        /// only means the first push comes a frame sooner.
        /// </summary>
        private const float PlayerRadius = 0.25f;

        /// <summary>
        /// Fat enough that even at the fastest speed and a low frame rate
        /// one frame's sweep stays well short of the wearer's middle, so the
        /// wall always pushes forward and never passes through.
        /// </summary>
        private const float WallRadius = 0.5f;
        private const float WallHeight = 3f;
        private const float WallCentreHeight = 0.5f;
        private static float Start => PlayerRadius + WallRadius;

        /// <summary>Horizontal speed, m/s along either axis, that counts as moving.</summary>
        private const float Moving = 1f;

        /// <summary>Upward speed, in m/s, that counts as a jump rather than a fall.</summary>
        private const float JumpSpeed = 0.6f;

        /// <summary>The same crouch thresholds as flight's.</summary>
        private const float CrouchBelow = 0.55f;
        private const float StandAbove = 0.68f;

        private const int Directions = 16;

        [MenuItem("Tools/Wirenook/Locomotion/Rebuild Dash")]
        public static void Rebuild()
        {
            FeaturePrefab.Edit(Prefab, root =>
            {
                // The anchor follows the avatar until a dash starts, then
                // holds where and which way the avatar was.
                var anchor = FeaturePrefab.Child(root, "Anchor");
                var constraint = FeaturePrefab.Ensure<VRCParentConstraint>(anchor);
                constraint.ClearSources();
                constraint.AddSource(new VRCConstraintSource { SourceTransform = root.transform, Weight = 1f });
                constraint.IsActive = true;
                constraint.Locked = true;
                constraint.FreezeToWorld = false;

                var wall = FeaturePrefab.Child(anchor, "Wall");
                wall.transform.localPosition = new Vector3(0f, WallCentreHeight, -Start);
                // Upright, so whatever height it meets the wearer at, it
                // pushes them level.
                var collider = FeaturePrefab.Ensure<CapsuleCollider>(wall);
                collider.isTrigger = false;
                collider.direction = 1;
                collider.radius = WallRadius;
                collider.height = WallHeight;
                collider.center = Vector3.zero;
                collider.enabled = false;
                // The player's own capsule collides with the Default layer.
                wall.layer = 0;

                var anchorPath = FeaturePrefab.PathTo(root, anchor.transform);
                var wallPath = FeaturePrefab.PathTo(root, wall.transform);

                var fx = ControllerBuilder.Rebuild(Controller);
                fx.Bool(OnJump).Bool(Hold).Float(Speed, DefaultSpeed).Float(AimX).Float(AimZ, 1f)
                    .Bool("IsLocal").Bool("Grounded", true).Bool("Seated")
                    .Float("VelocityX").Float("VelocityY").Float("VelocityZ").Float("Upright", 1f);
                var layer = fx.Layer("Dash");

                var rest = fx.Clip("Dash rest", clip => clip
                    .Constant(anchorPath, typeof(VRCParentConstraint), "FreezeToWorld", 0f)
                    .Constant(wallPath, typeof(CapsuleCollider), "m_Enabled", 0f));

                var off = layer.State("Off", rest);
                var armed = layer.State("Armed", rest);
                var aim = layer.State("Aim", rest);
                aim.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver,
                    Copy("VelocityX", AimX), Copy("VelocityZ", AimZ)));
                var aimForward = layer.State("Aim forward", rest);
                aimForward.Behaviour<VRCAvatarParameterDriver>(driver => Drive(driver,
                    Set(AimX, 0f), Set(AimZ, 1f)));
                var dash = layer.State("Dash", fx.Tree("Dash speed", Speed,
                    (0f, Sweep(fx, wallPath, anchorPath, SlowestSpeed)),
                    (1f, Sweep(fx, wallPath, anchorPath, FastestSpeed))));
                var recover = layer.State("Recover", rest);

                // Only the wearer's own copy ever leaves Off.
                off.To(armed).IfTrue("IsLocal");

                // A jump while moving, or the button held while moving: one
                // transition for each way of moving, as conditions only "and".
                foreach (var (axis, sign) in Ways)
                {
                    var jump = armed.To(aim).IfTrue(OnJump).IfFalse("Grounded").Greater("VelocityY", JumpSpeed);
                    Steady(jump);
                    Towards(jump, axis, sign);

                    var held = armed.To(aim).IfTrue(Hold);
                    Steady(held);
                    Towards(held, axis, sign);
                }

                var still = armed.To(aimForward).IfTrue(Hold)
                    .Less("VelocityX", Moving).Greater("VelocityX", -Moving)
                    .Less("VelocityZ", Moving).Greater("VelocityZ", -Moving);
                Steady(still);

                aim.To(dash).AfterTime(0f);
                aimForward.To(dash).AfterTime(0f);

                dash.To(recover).AfterTime(1f);
                dash.To(recover).Less("Upright", CrouchBelow);
                dash.To(recover).IfTrue("Seated");
                dash.To(recover).IfFalse(OnJump).IfFalse(Hold);

                // Another dash needs the ground under the wearer, or the button still held.
                recover.To(armed).IfTrue("Grounded").IfFalse(Hold);
                recover.To(armed).IfTrue(Hold);

                fx.Save();

                FeaturePrefab.Merge(root, fx.Controller);
                FeaturePrefab.Parameters(root,
                    Mine(OnJump, ParameterSyncType.Bool, 0f),
                    Mine(Hold, ParameterSyncType.Bool, 0f),
                    Mine(Speed, ParameterSyncType.Float, DefaultSpeed, saved: true),
                    Own(AimX), Own(AimZ, 1f));

                FeaturePrefab.InstallMenu(root);
                FeaturePrefab.MenuFolder(root, "Dash", "run");
                var onJump = FeaturePrefab.Child(root, "Menu On jump");
                FeaturePrefab.MenuToggle(onJump, "Dash on jump", "dash-jump", OnJump);
                Local(onJump);
                var hold = FeaturePrefab.Child(root, "Menu Hold");
                FeaturePrefab.MenuButton(hold, "Hold to dash", "dash-hold", Hold);
                Local(hold);
                var speed = FeaturePrefab.Child(root, "Menu Speed");
                FeaturePrefab.MenuRadial(speed, "Dash speed", "dash-speed", Speed, saved: true);
                Local(speed);

                // The wall is a collider, and VRChat disables colliders on
                // Android and iOS avatars altogether.
                FeaturePrefab.Describe(root, "dash", "Dash", "run", "dash", 79, pcOnly: true);
            });
            AssetDatabase.SaveAssets();
            Debug.Log("[locomotion] Rebuilt dash.");
        }

        private static readonly (string axis, int sign)[] Ways =
            { ("VelocityX", 1), ("VelocityX", -1), ("VelocityZ", 1), ("VelocityZ", -1) };

        /// <summary>Not crouched and not sitting: the conditions every dash starts under.</summary>
        private static void Steady(TransitionBuilder transition)
        {
            transition.Greater("Upright", StandAbove).IfFalse("Seated");
        }

        private static void Towards(TransitionBuilder transition, string axis, int sign)
        {
            if (sign > 0) transition.Greater(axis, Moving);
            else transition.Less(axis, -Moving);
        }

        /// <summary>
        /// The wall sweeping from just behind the anchor along each of
        /// <see cref="Directions"/> directions at <paramref name="speed"/>,
        /// chosen by the direction copied when the dash started. Every
        /// sample plays in step, so between two samples the wall moves along
        /// the direction in between.
        /// </summary>
        private static BlendTree Sweep(ControllerBuilder fx, string wallPath, string anchorPath, float speed)
        {
            var controller = fx.Controller;
            var tree = new BlendTree
            {
                name = "Dash sweep " + speed,
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = AimX,
                blendParameterY = AimZ,
                useAutomaticThresholds = false,
                hideFlags = HideFlags.HideInHierarchy,
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            // Never reached (a dash starts only when moving, or aimed
            // forward), but a directional tree wants a centre.
            tree.AddChild(fx.Clip("Dash rest"), Vector2.zero);
            for (var sample = 0; sample < Directions; sample++)
            {
                var radians = 2f * Mathf.PI * sample / Directions;
                var direction = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
                tree.AddChild(fx.Clip("Dash " + speed + " " + sample, clip =>
                {
                    clip.Constant(anchorPath, typeof(VRCParentConstraint), "FreezeToWorld", 1f, Seconds)
                        .Constant(wallPath, typeof(CapsuleCollider), "m_Enabled", 1f, Seconds);
                    var from = -Start;
                    var to = -Start + speed * Seconds;
                    clip.Curve(wallPath, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Linear(0f, direction.x * from, Seconds, direction.x * to))
                        .Curve(wallPath, typeof(Transform), "m_LocalPosition.y", AnimationCurve.Constant(0f, Seconds, WallCentreHeight))
                        .Curve(wallPath, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Linear(0f, direction.y * from, Seconds, direction.y * to));
                }), direction * Moving);
            }

            return tree;
        }

        private static VRC_AvatarParameterDriver.Parameter Copy(string source, string name) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Copy, source = source, name = name };

        private static VRC_AvatarParameterDriver.Parameter Set(string name, float value) =>
            new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value };

        private static void Drive(VRCAvatarParameterDriver driver, params VRC_AvatarParameterDriver.Parameter[] parameters)
        {
            driver.localOnly = true;
            driver.parameters = parameters.ToList();
        }

        /// <summary>Set from the wearer's own menu; nobody else hears of it.</summary>
        private static ParameterConfig Mine(string name, ParameterSyncType type, float defaultValue, bool saved = false) =>
            new ParameterConfig
            {
                nameOrPrefix = name, syncType = type, localOnly = true, saved = saved,
                defaultValue = defaultValue, hasExplicitDefaultValue = true,
            };

        /// <summary>Lives in the animator alone.</summary>
        private static ParameterConfig Own(string name, float defaultValue = 0f) =>
            new ParameterConfig
            {
                nameOrPrefix = name, syncType = ParameterSyncType.NotSynced, localOnly = true,
                defaultValue = defaultValue, hasExplicitDefaultValue = true,
            };

        private static void Local(GameObject holder)
        {
            var item = holder.GetComponent<ModularAvatarMenuItem>();
            item.isSynced = false;
            item.isSaved = item.Control.type == VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control.ControlType.RadialPuppet;
        }
    }
}
