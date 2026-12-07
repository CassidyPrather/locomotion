using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDKBase;

namespace Wirenook.Locomotion.Editor
{
    /// <summary>
    /// Plays the stepladder's generated animator on copies of its prefab,
    /// one as the wearer's client and one as a viewer's, and checks what
    /// the platform is told to stand under in each case: the lower foot,
    /// the hips of someone sitting with trackers on, and nothing decided
    /// by anyone but the wearer.
    ///
    /// VRChat's contacts, parameter drivers and constraints do not run in
    /// the editor. The check gives each contact's reading itself, carries
    /// out the drivers of each state an animator enters, and reads the
    /// weights the animator leaves on the constraints; where those weights
    /// put the platform is VRChat's to do.
    /// </summary>
    public static class StepladderCheck
    {
        private const float Frame = 1f / 60f;

        [MenuItem("Tools/Wirenook/Locomotion/Check Stepladder")]
        private static void Menu() => Debug.Log(Run());

        /// <returns>A report ending in "ok" or listing what failed.</returns>
        public static string Run()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StepladderBuild.Prefab);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(StepladderBuild.Controller);
            if (prefab == null || controller == null) return "FAILED\n  Rebuild the stepladder first.";

            var problems = new List<string>();
            var text = new StringBuilder();
            void Expect(bool held, string otherwise)
            {
                if (!held) problems.Add(otherwise);
            }

            using (var wearer = new Copy(prefab, controller, true))
            using (var viewer = new Copy(prefab, controller, false))
            {
                void Both(float seconds)
                {
                    for (var elapsed = 0f; elapsed < seconds; elapsed += Frame)
                    {
                        wearer.Step();
                        viewer.Hear(wearer);
                        viewer.Step();
                    }
                }

                // As it rests, before any animator has run: under the feet, at the right ankle.
                Expect(viewer.Under == "feet" && viewer.Foot == "right", "At rest the platform is under the " + viewer.Under + ", at the " + viewer.Foot + " ankle.");

                // Lifted half a metre, standing level.
                wearer.Stand(0.5f, 0.5f);
                Both(1.5f);
                Expect(wearer.Bool(StepladderBuild.Shown), "Half a metre up for a second and a half, the ladder is not out.");
                Expect(!wearer.Bool(StepladderBuild.Sitting), "Standing, the wearer is taken to be sitting.");

                // The sums the decisions are made by.
                wearer.Stand(0.62f, 0.5f);
                wearer.Step();
                wearer.Step();
                var lean = wearer.Float(StepladderBuild.Lean);
                Expect(Mathf.Abs(lean - 0.12f) < 0.005f, "The left ankle 12 cm above the right reads as " + lean.ToString("0.000") + " m.");
                var hanging = wearer.Float(StepladderBuild.Bend);
                Expect(Mathf.Abs(hanging + 2f * StepladderBuild.ThighArm) < 0.005f, "Both thighs hanging read as " + hanging.ToString("0.000") + ".");
                text.AppendLine("Sums: the left ankle 12 cm up reads " + lean.ToString("0.000") + " m; thighs hanging " + hanging.ToString("0.000") +
                                ", level " + (2f * StepladderBuild.ThighArm).ToString("0.000"));

                // The lower foot, for everyone.
                Both(0.5f);
                Expect(!wearer.Bool(StepladderBuild.LeftLower) && viewer.Foot == "right", "With the right foot lower the platform is at the " + viewer.Foot + " ankle.");
                wearer.Stand(0.5f, 0.62f);
                Both(0.5f);
                Expect(wearer.Bool(StepladderBuild.LeftLower), "With the left foot 12 cm lower, the wearer's client does not say so.");
                Expect(viewer.Foot == "left" && wearer.Foot == "left", "With the left foot lower the platform is at the " + viewer.Foot + " ankle for a viewer.");
                // Feet all but level: it stays where it is.
                wearer.Stand(0.5f, 0.5f - StepladderBuild.FootGap * 0.6f);
                Both(0.5f);
                Expect(viewer.Foot == "left", "Feet within " + (StepladderBuild.FootGap * 100f).ToString("0") + " cm of level, the platform changed feet.");
                wearer.Stand(0.62f, 0.5f);
                Both(0.5f);
                Expect(viewer.Foot == "right", "With the right foot lower again the platform is at the " + viewer.Foot + " ankle.");
                text.AppendLine("Feet: the platform is at the lower ankle for the wearer and a viewer, and stays put while they are within " +
                                (StepladderBuild.FootGap * 100f).ToString("0") + " cm of level");

                // Sitting, with and without trackers.
                wearer.Stand(0.5f, 0.5f);
                wearer.Thighs(1f, 1f);
                wearer.Int("TrackingType", 3);
                Both(1f);
                Expect(!wearer.Bool(StepladderBuild.Sitting) && viewer.Under == "feet", "Without trackers on the legs, bent thighs move the platform under the hips.");
                wearer.Int("TrackingType", 6);
                Both(1f);
                Expect(wearer.Bool(StepladderBuild.Sitting), "Sitting with trackers on, the wearer's client does not say so.");
                Expect(viewer.Under == "hips" && wearer.Under == "hips", "Sitting with trackers on, the platform is under the " + viewer.Under + " for a viewer.");
                Expect(wearer.Bool(StepladderBuild.Shown), "Sitting, the ladder went away.");

                // One knee lifted high is not sitting, and does not end it either.
                wearer.Thighs(1f, -1f);
                Both(1f);
                Expect(viewer.Under == "hips", "One leg straightened while sitting and the platform left the hips.");
                wearer.Thighs(-1f, -1f);
                Both(1f);
                Expect(!wearer.Bool(StepladderBuild.Sitting) && viewer.Under == "feet", "Standing up again, the platform is still under the " + viewer.Under + ".");
                wearer.Thighs(1f, -1f);
                Both(1f);
                Expect(viewer.Under == "feet", "One knee lifted high while standing and the platform went under the hips.");
                // A high step, over before the dwell.
                wearer.Thighs(-1f, -1f);
                Both(0.5f);
                wearer.Thighs(1f, 1f);
                Both(0.15f);
                wearer.Thighs(-1f, -1f);
                Both(0.6f);
                Expect(!wearer.Bool(StepladderBuild.Sitting), "Thighs bent for a sixth of a second counted as sitting.");
                text.AppendLine("Sitting: under the hips with trackers on hips and feet, for the wearer and a viewer; not without them, not for one knee, not for a moment");

                // Down again.
                wearer.Stand(0.05f, 0.05f);
                Both(1f);
                Expect(!wearer.Bool(StepladderBuild.Shown), "Back on the ground, the ladder is still out.");
            }

            // Someone else's copy decides nothing, whatever it reads.
            using (var other = new Copy(prefab, controller, false))
            {
                other.Stand(0.5f, 0.7f);
                other.Thighs(1f, 1f);
                other.Int("TrackingType", 6);
                for (var elapsed = 0f; elapsed < 2f; elapsed += Frame) other.Step();
                Expect(!other.Bool(StepladderBuild.Shown) && !other.Bool(StepladderBuild.LeftLower) && !other.Bool(StepladderBuild.Sitting),
                    "A copy on someone else's client decided something for itself.");
                text.AppendLine("Someone else's copy: decides nothing");
            }

            return text + (problems.Count == 0 ? "ok" : "FAILED\n  " + string.Join("\n  ", problems.Distinct()));
        }

        /// <summary>One client's copy of the prefab, with the client's work done for it.</summary>
        private sealed class Copy : IDisposable
        {
            private readonly GameObject _instance;
            private readonly Animator _animator;
            private readonly bool _local;
            private readonly List<Dictionary<int, AnimatorState>> _states = new List<Dictionary<int, AnimatorState>>();
            private readonly int[] _current;
            private readonly VRCPositionConstraint _low;
            private readonly VRCPositionConstraint _sole;
            private float _hips = 0.9f;

            public Copy(GameObject prefab, AnimatorController controller, bool local)
            {
                _local = local;
                _instance = UnityEngine.Object.Instantiate(prefab);
                _instance.hideFlags = HideFlags.HideAndDontSave;
                _animator = _instance.AddComponent<Animator>();
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animator.runtimeAnimatorController = controller;
                _low = _instance.transform.Find("Feet/Low").GetComponent<VRCPositionConstraint>();
                _sole = _instance.transform.Find("Sole").GetComponent<VRCPositionConstraint>();
                foreach (var layer in controller.layers)
                {
                    _states.Add(layer.stateMachine.states.ToDictionary(
                        state => Animator.StringToHash(layer.name + "." + state.state.name), state => state.state));
                }

                _current = new int[controller.layers.Length];
                // Read before the animator has moved anything.
                Foot = Which(_low, "left", "right");
                Under = Which(_sole, "feet", "hips");
                _animator.Rebind();
                _animator.SetBool("IsLocal", local);
                _animator.SetBool("Grounded", true);
                _animator.SetInteger("TrackingType", 3);
                Thighs(-1f, -1f);
            }

            /// <summary>Which ankle the platform's height is taken from; "between" part way.</summary>
            public string Foot { get; private set; }

            /// <summary>What the platform is under; "between" part way.</summary>
            public string Under { get; private set; }

            public bool Bool(string name) => _animator.GetBool(name);
            public float Float(string name) => _animator.GetFloat(name);
            public void Int(string name, int value) => _animator.SetInteger(name, value);

            /// <summary>The ankles' heights above the ground, as the contacts would read them on the wearer's client.</summary>
            public void Stand(float left, float right)
            {
                if (!_local) return;
                _animator.SetFloat(StepladderBuild.HeightOf("LeftFoot"), left);
                _animator.SetFloat(StepladderBuild.HeightOf("RightFoot"), right);
                // The platform's own reading follows whichever ankle the client has named.
                _lowest = (left, right);
                _hips = Mathf.Max(left, right) + 0.8f;
                Thighs(_bent.left, _bent.right);
            }

            private (float left, float right) _lowest;
            private (float left, float right) _bent = (-1f, -1f);

            /// <summary>Each thigh from -1, hanging straight, to 1, level.</summary>
            public void Thighs(float left, float right)
            {
                _bent = (left, right);
                if (!_local) return;
                _animator.SetFloat(StepladderBuild.HeightOf("LeftThigh"), _hips);
                _animator.SetFloat(StepladderBuild.HeightOf("RightThigh"), _hips);
                _animator.SetFloat(StepladderBuild.HeightOf("LeftThighArm"), _hips + left * StepladderBuild.ThighArm);
                _animator.SetFloat(StepladderBuild.HeightOf("RightThighArm"), _hips + right * StepladderBuild.ThighArm);
            }

            /// <summary>The synced bits arrive from the wearer.</summary>
            public void Hear(Copy wearer)
            {
                foreach (var name in new[] { StepladderBuild.Shown, StepladderBuild.Auto, StepladderBuild.LeftLower, StepladderBuild.Sitting })
                    _animator.SetBool(name, wearer._animator.GetBool(name));
                _animator.SetInteger("TrackingType", wearer._animator.GetInteger("TrackingType"));
            }

            public void Step()
            {
                if (_local)
                {
                    // The contact under the platform: the ankle the weights name, less the sole.
                    var weight = _low.Sources[0].Weight;
                    _animator.SetFloat(StepladderBuild.Height, Mathf.Lerp(_lowest.right, _lowest.left, weight) - 0.09f);
                }

                _animator.Update(Frame);
                for (var layer = 0; layer < _current.Length; layer++)
                {
                    var now = _animator.GetCurrentAnimatorStateInfo(layer).fullPathHash;
                    if (now == _current[layer]) continue;
                    _current[layer] = now;
                    if (!_states[layer].TryGetValue(now, out var state)) continue;
                    foreach (var driver in state.behaviours.OfType<VRCAvatarParameterDriver>())
                    {
                        if (driver.localOnly && !_local) continue;
                        foreach (var change in driver.parameters)
                        {
                            if (change.type != VRC_AvatarParameterDriver.ChangeType.Set)
                                throw new NotSupportedException("The check does not stand in for a driver's " + change.type + ".");
                            _animator.SetBool(change.name, change.value != 0f);
                        }
                    }
                }

                Foot = Which(_low, "left", "right");
                Under = Which(_sole, "feet", "hips");
            }

            private static string Which(VRCPositionConstraint constraint, string first, string second)
            {
                var weight = constraint.Sources[0].Weight;
                var other = constraint.Sources[1].Weight;
                if (weight > 0.99f && other < 0.01f) return first;
                if (weight < 0.01f && other > 0.99f) return second;
                return "between";
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(_instance);
            }
        }
    }
}
