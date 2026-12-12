using System.Collections.Generic;
using System.Linq;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using Wirenook.Assets;
using Wirenook.Assets.Editor;

namespace Wirenook.Locomotion.Editor
{
    /// <summary>
    /// Generates the stepladder: something to stand on when the wearer has
    /// lifted themselves off the floor by moving their play space.
    ///
    /// VRChat keeps an avatar's root on the ground under the player while
    /// tracking carries the body wherever the headset is, so someone who has
    /// dragged their play space up half a metre is seen hovering. The ladder
    /// fills the gap: a base on the ground under the feet, a platform under
    /// the soles, and steps spread evenly between the two.
    ///
    /// Nothing about its shape is animated or synced. Each step is held by a
    /// constraint at a fixed share of the way from the base to the platform,
    /// and both ends follow the body as every viewer sees it, so it is the
    /// right height on every client by construction.
    ///
    /// Whether it is out is one synced bit, decided on the wearer's client:
    /// a contact on the ground under each ankle reads how high it is, and
    /// the ladder comes out when both have been above one height for a
    /// moment and goes away when either drops below a lower one. The gap between the two keeps
    /// it from flickering at the edge, and deciding in one place keeps every
    /// viewer in agreement.
    ///
    /// What the platform is under is two more synced bits, decided the same
    /// way. It stands between the feet at the height of the lower one, and
    /// which one that is is the first bit: a constraint cannot take the
    /// lower of two heights, so the wearer's client reads both and says.
    /// The second is that the wearer is sitting, with trackers on hips and
    /// feet to say so: then the platform is under the hips, where a seat
    /// would be, and the feet hang where they like.
    /// </summary>
    public static class StepladderBuild
    {
        public const string Package = "Packages/net.wirenook.locomotion";
        public const string Prefab = Package + "/Prefabs/Wirenook Stepladder.prefab";
        public const string Controller = Package + "/Generated/stepladder-fx.controller";

        /// <summary>
        /// Synced: the wearer stands above the ground, on a play space moved
        /// up. The ladder is out while this and <see cref="Auto"/> are both
        /// on. With the switch off there is no ladder, and the bit is what
        /// the walk goes by instead: a wearer who travels up there flies
        /// (LocomotionControllers).
        /// </summary>
        public const string Shown = "WN/Ladder";

        /// <summary>The menu switch: the ladder comes out when the wearer is up there.</summary>
        public const string Auto = "WN/LadderAuto";

        /// <summary>Synced: the left foot is the lower of the two.</summary>
        public const string LeftLower = "WN/LadderLeft";

        /// <summary>Synced: the platform is under the hips, because the wearer is sitting.</summary>
        public const string Sitting = "WN/LadderSit";

        private const string Tag = "Wirenook/Stepladder/Feet";

        /// <summary>How far the left ankle is above the right, in metres: worked out from a reading of each.</summary>
        public const string Lean = "WN/LadderLean";

        /// <summary>
        /// How far the thighs are bent, from -2 x <see cref="ThighArm"/>
        /// (both hanging straight down) through nought (both halfway to
        /// level) to +2 x <see cref="ThighArm"/> (both level): worked out
        /// from two readings of each.
        /// </summary>
        public const string Bend = "WN/LadderBend";

        /// <summary>The height of one point above the ground, as its own contact reads it.</summary>
        public static string HeightOf(string point) => "WN/Ladder" + point + "_SenderLocalPositionY";

        /// <summary>VRChat's own: 6 is trackers on hips and both feet.</summary>
        private const string TrackingType = "TrackingType";
        private const int FullBody = 6;

        /// <summary>Steps in the model, counting the platform.</summary>
        private const int Steps = 8;

        /// <summary>Metres the soles must be off the ground for the ladder to come out, and to go away again.</summary>
        public const float RaiseAbove = 0.30f;
        public const float LowerBelow = 0.18f;

        /// <summary>Seconds the feet must stay up first, so a hop does not count.</summary>
        private const float DwellSeconds = 0.4f;

        /// <summary>How far below the ankle joint the sole is, for a figure about 1.7 m tall.</summary>
        private const float AnkleHeight = 0.09f;

        /// <summary>How far below the hip bone a seat would be, for the same figure.</summary>
        private const float SeatDrop = 0.10f;

        /// <summary>Metres one ankle must be below the other to become the one the platform is under.</summary>
        public const float FootGap = 0.03f;

        /// <summary>Seconds the platform takes to change feet, and to move between feet and hips.</summary>
        private const float FootSeconds = 0.15f;
        private const float SitSeconds = 0.3f;

        /// <summary>
        /// A point on each thigh, this far down and this far forward of the
        /// hip joint with the leg hanging straight. It is level with the
        /// joint when the thigh is halfway between hanging and level, below
        /// it before and above it after, whatever the length of the leg:
        /// which is all the sitting needs to know.
        /// </summary>
        public const float ThighArm = 0.15f;

        /// <summary>
        /// <see cref="Bend"/> above which the wearer is sitting, and below
        /// which standing again. Either side of halfway by about six
        /// degrees in each leg. One knee lifted high with the other leg
        /// straight comes to nought, and changes nothing.
        /// </summary>
        public const float SitAbove = 0.06f;
        public const float StandBelow = -0.06f;

        /// <summary>Seconds the thighs must stay bent first, so a high step does not count.</summary>
        private const float SitDwellSeconds = 0.3f;

        [MenuItem("Tools/Wirenook/Locomotion/Rebuild Stepladder")]
        public static void Rebuild()
        {
            FeaturePrefab.Edit(Prefab, root =>
            {
                // The root of an avatar is on the ground and upright, so a
                // contact there reads a point's height as its own Y. Each
                // point read has a receiver of its own, with a tag of its
                // own: a receiver reports one sender.
                var ground = FeaturePrefab.Child(root, "Ground");
                void Read(GameObject point, string tag, string parameter, GameObject at)
                {
                    var sender = FeaturePrefab.Ensure<VRCContactSender>(point);
                    sender.shapeType = ContactBase.ShapeType.Sphere;
                    sender.radius = 0.05f;
                    sender.localOnly = true;
                    sender.collisionTags = new List<string> { tag };

                    var receiver = FeaturePrefab.Ensure<VRCContactReceiver>(at);
                    receiver.shapeType = ContactBase.ShapeType.Sphere;
                    // As far as a contact reaches; beyond it the reading stops
                    // and the ladder goes away.
                    receiver.radius = 3f;
                    receiver.localOnly = true;
                    receiver.allowSelf = true;
                    receiver.allowOthers = false;
                    receiver.collisionTags = new List<string> { tag };
                    receiver.receiverType = ContactReceiver.ReceiverType.Constant;
                    receiver.parameter = parameter;
                    receiver.advancedParameters = ContactReceiver.AdvancedParameter.SenderLocalPosition;
                }

                // The point midway between the ankles.
                var feet = FeaturePrefab.Child(root, "Feet");
                var between = Follow(feet);
                var ankles = new List<Transform>();
                foreach (var (name, bone) in new[] { ("Left Foot", HumanBodyBones.LeftFoot), ("Right Foot", HumanBodyBones.RightFoot) })
                {
                    var point = FeaturePrefab.Child(root, name);
                    FeaturePrefab.AttachToBone(point, bone);
                    between.AddSource(new VRCConstraintSource { SourceTransform = point.transform, Weight = 1f });
                    ankles.Add(point.transform);
                    Read(point, Tag + "/" + name, "WN/Ladder" + name.Replace(" ", ""), FeaturePrefab.Child(ground, name));
                }

                // The same point sideways, at the height of one ankle: the
                // lower, which the wearer's client names. It is the right
                // one as it rests, for anyone whose animator has yet to run.
                var stale = feet.transform.Find("Sole");
                if (stale != null) Object.DestroyImmediate(stale.gameObject);
                var low = FeaturePrefab.Child(feet, "Low");
                var lower = Follow(low);
                lower.AffectsPositionX = false;
                lower.AffectsPositionZ = false;
                lower.AddSource(new VRCConstraintSource { SourceTransform = ankles[0], Weight = 0f });
                lower.AddSource(new VRCConstraintSource { SourceTransform = ankles[1], Weight = 1f });

                // Where the platform is when it is under the feet. Through
                // 0.2.2 it had a contact of its own to read its height by;
                // the two ankles' readings say as much between them, and an
                // Android or iOS avatar has sixteen contacts in all.
                var stand = FeaturePrefab.Child(low, "Stand");
                stand.transform.localPosition = new Vector3(0f, -AnkleHeight, 0f);
                foreach (var spent in new Component[] { stand.GetComponent<VRCContactSender>(), ground.GetComponent<VRCContactReceiver>() })
                    if (spent != null) Object.DestroyImmediate(spent);

                // Where it is when it is under the hips. The points on the
                // hips and thighs keep the avatar's own axes as it stands
                // at rest, whatever the rig's bones are turned to, so that
                // "down" and "forward" below mean what they say.
                GameObject OnBone(string name, HumanBodyBones bone)
                {
                    var point = FeaturePrefab.Child(root, name);
                    FeaturePrefab.AttachToBone(point, bone);
                    FeaturePrefab.Ensure<ModularAvatarBoneProxy>(point).attachmentMode = BoneProxyAttachmentMode.AsChildKeepRotation;
                    return point;
                }

                var seat = FeaturePrefab.Child(OnBone("Hips", HumanBodyBones.Hips), "Seat");
                seat.transform.localPosition = new Vector3(0f, -SeatDrop, 0f);

                foreach (var (name, bone) in new[] { ("Left Thigh", HumanBodyBones.LeftUpperLeg), ("Right Thigh", HumanBodyBones.RightUpperLeg) })
                {
                    var joint = OnBone(name, bone);
                    var arm = FeaturePrefab.Child(joint, "Arm");
                    arm.transform.localPosition = new Vector3(0f, -ThighArm, ThighArm);
                    var key = name.Replace(" ", "");
                    var jointRead = FeaturePrefab.Child(ground, name);
                    var armRead = FeaturePrefab.Child(ground, name + " Arm");
                    Read(joint, Tag + "/" + name, "WN/Ladder" + key, jointRead);
                    Read(arm, Tag + "/" + name + " Arm", "WN/Ladder" + key + "Arm", armRead);
                    // The thighs are read on PC alone: eight contacts, and
                    // an Android or iOS avatar past sixteen loses all of its
                    // dynamics. Worn there the readings rest at nought, which
                    // is standing; seen there, the bit a PC wearer's client
                    // sends moves the platform all the same.
                    foreach (var read in new[] { joint, jointRead, armRead }) FeaturePrefab.Ensure<WirenookPcOnly>(read);
                }

                // The platform: under the feet, or under the hips.
                var sole = FeaturePrefab.Child(root, "Sole");
                var platform = Follow(sole);
                platform.AddSource(new VRCConstraintSource { SourceTransform = stand.transform, Weight = 1f });
                platform.AddSource(new VRCConstraintSource { SourceTransform = seat.transform, Weight = 0f });

                // The base stays on the ground and follows the platform sideways.
                var foot = FeaturePrefab.Child(root, "Base");
                var under = Follow(foot);
                under.AddSource(new VRCConstraintSource { SourceTransform = sole.transform, Weight = 1f });
                under.AffectsPositionY = false;

                var model = FeaturePrefab.Model(foot, Package + "/Models/ladder.fbx");
                var parts = new List<string> { FeaturePrefab.PathTo(root, FeaturePrefab.Bone(model, "Ladder.Base")) };
                for (var step = 1; step <= Steps; step++)
                {
                    var bone = FeaturePrefab.Bone(model, "Ladder.S" + step);
                    var share = (float)step / Steps;
                    var hold = Follow(bone.gameObject);
                    hold.AddSource(new VRCConstraintSource { SourceTransform = foot.transform, Weight = 1f - share });
                    hold.AddSource(new VRCConstraintSource { SourceTransform = sole.transform, Weight = share });
                    parts.Add(FeaturePrefab.PathTo(root, bone));
                }

                var fx = ControllerBuilder.Rebuild(Controller);
                fx.Bool(Shown).Bool(Auto, true).Bool("IsLocal").Bool("Grounded", true).Bool("Seated");
                fx.Bool(LeftLower).Bool(Sitting).Int(TrackingType).Float(Lean).Float(Bend);
                var readings = new[] { "LeftFoot", "RightFoot", "LeftThigh", "RightThigh", "LeftThighArm", "RightThighArm" };
                foreach (var reading in readings) fx.Float(HeightOf(reading));

                // Every part is scaled by itself. Scaling the bone above them
                // would put the steps' constraints under a parent of no size,
                // where a position in the world has no answer.
                AnimationClip Parts(string name, AnimationCurve scale) => fx.Clip("Stepladder " + name, clip =>
                {
                    foreach (var part in parts) PopToggle.Scale(clip, part, scale);
                });
                var layer = fx.Layer("Stepladder");
                var off = layer.State("Off", Parts("off", AnimationCurve.Constant(0f, 1f / 60f, 0f)));
                var appear = layer.State("Appear", Parts("appear", PopToggle.Overshoot(0f, 1f, PopToggle.AppearSeconds)));
                var on = layer.State("On", Parts("on", AnimationCurve.Constant(0f, 1f / 60f, 1f)));
                var disappear = layer.State("Disappear", Parts("disappear", PopToggle.Overshoot(1f, 0f, PopToggle.DisappearSeconds)));
                off.To(appear).IfTrue(Shown).IfTrue(Auto);
                appear.To(on).AfterTime(1f);
                on.To(disappear).IfFalse(Shown).Or().IfFalse(Auto);
                disappear.To(off).AfterTime(1f);

                // The wearer's client decides. A hop leaves the ground, and
                // a seat lifts the feet without lifting the play space, so
                // neither counts. The height it goes by is the lower sole's:
                // up is both ankles above a height, down is either below it.
                // It decides this whether or not the ladder may come out:
                // the switch is the ladder's, and where the wearer stands is
                // a fact the walk wants as well.
                var (left, right) = (HeightOf("LeftFoot"), HeightOf("RightFoot"));
                const float raise = RaiseAbove + AnkleHeight, drop = LowerBelow + AnkleHeight;
                var watch = fx.Layer("Stepladder Watch");
                var down = watch.State("Down");
                var rising = watch.State("Rising", fx.Clip("Stepladder dwell", clip => clip.Hold(DwellSeconds)));
                var up = watch.State("Up");
                down.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, Shown, 0f));
                up.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, Shown, 1f));
                down.To(rising).IfTrue("IsLocal").IfTrue("Grounded").IfFalse("Seated").Greater(left, raise).Greater(right, raise);
                rising.To(down).Less(left, raise).Or().Less(right, raise).Or().IfFalse("Grounded").Or().IfTrue("Seated");
                rising.To(up).AfterTime(1f);
                up.To(down).Less(left, drop).Or().Less(right, drop).Or().IfTrue("Seated");

                // An animator cannot compare two parameters, but a blend
                // tree can add and subtract them: every reading weighs a
                // clip that sets a sum to one or to minus one.
                var sums = new List<(string sum, float sign, string weight)>
                {
                    (Lean, 1f, HeightOf("LeftFoot")), (Lean, -1f, HeightOf("RightFoot")),
                    (Bend, 1f, HeightOf("LeftThighArm")), (Bend, -1f, HeightOf("LeftThigh")),
                    (Bend, 1f, HeightOf("RightThighArm")), (Bend, -1f, HeightOf("RightThigh")),
                };
                var measure = fx.Direct("Stepladder measure", sums[0].weight, sums.Select(term =>
                    (Motion)fx.Clip("Stepladder " + term.weight.Substring("WN/Ladder".Length).Split('_')[0] + (term.sign > 0f ? " up" : " down"),
                        clip => clip.Parameter(term.sum, term.sign))).ToArray());
                var terms = measure.children;
                for (var index = 0; index < terms.Length; index++) terms[index].directBlendParameter = sums[index].weight;
                measure.children = terms;
                fx.Layer("Stepladder Measure").State("Measure", measure);

                // Which foot, and feet or hips: the wearer's client decides
                // each, and everyone's moves the platform's weights to suit.
                AnimationClip Weights(string name, GameObject held, float first) => fx.Clip("Stepladder " + name, clip =>
                {
                    var path = FeaturePrefab.PathTo(root, held.transform);
                    clip.Constant(path, typeof(VRCPositionConstraint), "Sources.source0.Weight", first);
                    clip.Constant(path, typeof(VRCPositionConstraint), "Sources.source1.Weight", 1f - first);
                });

                var side = fx.Layer("Stepladder Foot");
                var onRight = side.State("Right", Weights("right foot", low, 0f));
                var onLeft = side.State("Left", Weights("left foot", low, 1f));
                onRight.To(onLeft).Fade(FootSeconds).IfTrue(LeftLower);
                onLeft.To(onRight).Fade(FootSeconds).IfFalse(LeftLower);

                var sideWatch = fx.Layer("Stepladder Foot Watch");
                var rightLower = sideWatch.State("Right Lower");
                var leftLower = sideWatch.State("Left Lower");
                rightLower.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, LeftLower, 0f));
                leftLower.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, LeftLower, 1f));
                rightLower.To(leftLower).IfTrue("IsLocal").Less(Lean, -FootGap);
                leftLower.To(rightLower).Greater(Lean, FootGap);

                var where = fx.Layer("Stepladder Under");
                var underFeet = where.State("Feet", Weights("under the feet", sole, 1f));
                var underHips = where.State("Hips", Weights("under the hips", sole, 0f));
                underFeet.To(underHips).Fade(SitSeconds).IfTrue(Sitting);
                underHips.To(underFeet).Fade(SitSeconds).IfFalse(Sitting);

                // Sitting is told from the thighs, and only with trackers on
                // the hips and feet: without them the legs are VRChat's
                // guess, and a guess is nothing to move the platform by.
                var sitWatch = fx.Layer("Stepladder Sit Watch");
                var standing = sitWatch.State("Standing");
                var settling = sitWatch.State("Settling", fx.Clip("Stepladder sit dwell", clip => clip.Hold(SitDwellSeconds)));
                var sat = sitWatch.State("Sitting");
                standing.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, Sitting, 0f));
                sat.Behaviour<VRCAvatarParameterDriver>(driver => SetLocally(driver, Sitting, 1f));
                standing.To(settling).IfTrue("IsLocal").Equal(TrackingType, FullBody).Greater(Bend, SitAbove);
                settling.To(standing).Less(Bend, SitAbove).Or().NotEqual(TrackingType, FullBody);
                settling.To(sat).AfterTime(1f);
                sat.To(standing).Less(Bend, StandBelow).Or().NotEqual(TrackingType, FullBody);
                fx.Save();

                FeaturePrefab.Merge(root, fx.Controller);
                var parameters = new List<ParameterConfig>
                {
                    FeaturePrefab.SyncedBool(Shown),
                    FeaturePrefab.SyncedBool(Auto, true),
                    FeaturePrefab.SyncedBool(LeftLower),
                    FeaturePrefab.SyncedBool(Sitting),
                };
                foreach (var local in new[] { Lean, Bend }.Concat(readings.Select(HeightOf)))
                    parameters.Add(new ParameterConfig { nameOrPrefix = local, syncType = ParameterSyncType.NotSynced, localOnly = true });
                FeaturePrefab.Parameters(root, parameters.ToArray());
                FeaturePrefab.InstallMenu(root);
                FeaturePrefab.MenuToggle(root, "Stepladder", "ladder", Auto);
                FeaturePrefab.Describe(root, "stepladder", "Stepladder", "ladder", "stepladder", 20, joinAvatarMesh: true);
            });
            AssetDatabase.SaveAssets();
            Debug.Log("[locomotion] Rebuilt the stepladder.");
        }

        private static VRCPositionConstraint Follow(GameObject target)
        {
            var constraint = FeaturePrefab.Ensure<VRCPositionConstraint>(target);
            constraint.ClearSources();
            constraint.IsActive = true;
            // Unlocked constraints re-measure their offset instead of moving the object.
            constraint.Locked = true;
            constraint.FreezeToWorld = false;
            constraint.PositionOffset = Vector3.zero;
            return constraint;
        }

        private static void SetLocally(VRCAvatarParameterDriver driver, string name, float value)
        {
            driver.localOnly = true;
            driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>
            {
                new VRC_AvatarParameterDriver.Parameter { type = VRC_AvatarParameterDriver.ChangeType.Set, name = name, value = value },
            };
        }
    }
}
