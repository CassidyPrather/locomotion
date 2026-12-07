using System;
using System.IO;
using System.Linq;
using System.Text;
using nadena.dev.modular_avatar.core;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using Wirenook.Assets.Editor;

namespace Wirenook.Locomotion.Editor
{
    public sealed class FlightLocomotionOptions
    {
        /// <summary>The humanoid model or prefab the flying is baked on.</summary>
        public string RigPath;

        /// <summary>Where the controller goes.</summary>
        public string Folder;

        public string PrefabPath;

        /// <summary>The feature's id and label, as <see cref="FeaturePrefab.Describe"/> takes them.</summary>
        public string Id = "flight-locomotion";
        public string Label = "Flight locomotion";

        /// <summary>The style whose arms and reach the flier has. Null is the package's own.</summary>
        public GaitProfile Style;
    }

    /// <summary>
    /// Flying for an avatar that otherwise moves as VRChat moves it: a Base
    /// controller that is VRChat's default one, playing the default's own
    /// motions, with the package's state for flying added and its shapes
    /// baked on the avatar's rig. The prefab installs it in place of the
    /// default Base layer; the Additive layer is left as VRChat has it.
    ///
    /// An avatar with the package's own walk, or motions of its own through
    /// <see cref="CustomLocomotion"/>, has flying in that bake and does not
    /// need this.
    /// </summary>
    public static class FlightLocomotion
    {
        public const string BaseFile = LocomotionControllers.BaseFile;

        /// <summary>
        /// Bakes, checks what was baked, writes the controller and the
        /// prefab, and checks the controller by running it. Returns a
        /// report; throws when a check fails.
        /// </summary>
        public static string Build(FlightLocomotionOptions options)
        {
            var rigSource = AssetDatabase.LoadAssetAtPath<GameObject>(options.RigPath);
            if (rigSource == null) throw new FileNotFoundException("No model or prefab at " + options.RigPath + ".", options.RigPath);
            var style = options.Style ?? new GaitProfile();

            FlightClips desktop, tracked;
            BodyProportions body;
            using (var rig = new HumanoidRig(rigSource))
            {
                body = rig.Measured;
                if (!body.IsValid) throw new InvalidOperationException("Could not measure usable body proportions from " + options.RigPath + ".");
                desktop = Bake("", style, 1f, rig, body);
                tracked = Bake("tracked ", style.ForTrackedUpperBody(), LocomotionBake.TrackedLeanShare, rig, body);
            }

            var baked = BakeVerifier.VerifyFlight(desktop, tracked, body, rigSource);
            if (!baked.Passed)
            {
                throw new InvalidOperationException("The flying baked for " + options.RigPath + " did not pass its checks; nothing was written.\n" + baked.Report);
            }

            string folder = options.Folder.Replace('\\', '/').TrimEnd('/');
            AssetFolders.Ensure(folder);
            var controller = LocomotionControllers.BuildDefaultWithFlight(desktop, tracked, folder + "/" + BaseFile);
            FeaturePrefab.Edit(options.PrefabPath, root =>
            {
                FeaturePrefab.Describe(root, options.Id, options.Label, "locomotion", "");
                var merge = root.GetComponents<ModularAvatarMergeAnimator>()
                                .FirstOrDefault(existing => existing.layerType == VRCAvatarDescriptor.AnimLayerType.Base)
                            ?? root.AddComponent<ModularAvatarMergeAnimator>();
                merge.animator = controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.Base;
                merge.mergeAnimatorMode = MergeAnimatorMode.Replace;
                merge.pathMode = MergeAnimatorPathMode.Absolute;
                merge.matchAvatarWriteDefaults = false;
                merge.deleteAttachedAnimator = false;
            });
            AssetDatabase.SaveAssets();

            if (!ControllerVerifier.VerifyStates(rigSource, controller, out string states))
            {
                throw new InvalidOperationException("The Base controller written to " + folder + " did not pass its checks; do not ship it.\n" + states);
            }

            var report = new StringBuilder("Baked flying for " + rigSource.name + " into " + folder + "\n");
            string clips = baked.Report.ToString();
            report.Append(clips.Substring(0, clips.IndexOf('\n') + 1)).Append(states);
            return report + "prefab: " + options.PrefabPath;
        }

        internal static FlightClips Bake(string prefix, GaitProfile style, float tipShare, HumanoidRig rig, BodyProportions body)
        {
            BakedClip Loop(string name, IPoseCycle cycle) => HumanoidClipBaker.Bake(prefix + name, cycle, rig, body);
            var flight = new FlightClips
            {
                Hover = Loop("fly hover", new FlightCycle(style, body, 0f, 0f, FlightMoment.Level, tipShare)),
                Rising = Loop("fly rising", new FlightCycle(style, body, 0f, 0f, FlightMoment.Rising, tipShare)),
                Sinking = Loop("fly sinking", new FlightCycle(style, body, 0f, 0f, FlightMoment.Sinking, tipShare)),
            };
            foreach (var (name, right, forward) in LocomotionBake.FlightSamples)
            {
                var cycle = new FlightCycle(style, body, right, forward, FlightMoment.Level, tipShare);
                flight.Moving.Add(new MovingClip { Clip = Loop(name, cycle), Velocity = new Vector2(right, forward) });
            }

            return flight;
        }
    }
}
