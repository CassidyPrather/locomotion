using System;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Dynamics.Constraint.Components;

namespace Wirenook.Locomotion.Editor
{
    /// <summary>
    /// Plays the dash's generated animator on a copy of its prefab, frame by
    /// frame, and checks what the wall does in each case that matters for
    /// safety: someone else's copy, a jump, a crouch, switching off, holding
    /// and letting go. VRChat's parameter drivers do not run in the editor,
    /// so the check sets the copied direction itself, as the driver would.
    /// </summary>
    public static class DashCheck
    {
        private const float Frame = 1f / 90f;

        [MenuItem("Tools/Wirenook/Locomotion/Check Dash")]
        public static void Run()
        {
            var log = new StringBuilder();
            Case(log, "someone else's copy never pushes", sim =>
            {
                sim.Set("IsLocal", false).Set(DashBuild.OnJump, true).Set(DashBuild.Hold, true).Set("VelocityZ", 4f)
                    .Set("Grounded", false).Set("VelocityY", 2f);
                for (var i = 0; i < 90; i++) { sim.Step(); Expect(!sim.Solid, "remote copy solid at frame " + i); }
            });

            Case(log, "a jump while running dashes forward once, then waits for the ground", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.OnJump, true).Set("VelocityZ", 4f).Set("WN/Dash/X", 0f).Set("WN/Dash/Z", 4f);
                sim.Steps(10);
                Expect(!sim.Solid, "solid before the jump");
                sim.Set("Grounded", false).Set("VelocityY", 2.5f);
                var started = -1;
                for (var i = 0; i < 6 && started < 0; i++) { sim.Step(); if (sim.Solid) started = i; }
                Expect(started >= 0, "no dash within six frames of the jump");
                Expect(sim.Frozen, "anchor not frozen during the dash");
                var z0 = sim.Wall.z;
                sim.Steps(9);
                var speed = (sim.Wall.z - z0) / (9 * Frame);
                var expected = Mathf.Lerp(DashBuild.SlowestSpeed, DashBuild.FastestSpeed, 0.25f);
                log.AppendLine($"    wall speed {speed:0.00} m/s (dial at 0.25 wants {expected:0.00}); sideways {sim.Wall.x:0.000}");
                Expect(Mathf.Abs(speed - expected) < 0.5f, "wall speed " + speed);
                Expect(Mathf.Abs(sim.Wall.x) < 0.01f, "wall drifts sideways");
                sim.Steps(Mathf.CeilToInt(DashBuild.Seconds / Frame) + 3);
                Expect(!sim.Solid, "still solid after the dash's time");
                Expect(!sim.Frozen, "anchor still frozen after the dash");
                // Still in the air: no second dash.
                for (var i = 0; i < 60; i++) { sim.Step(); Expect(!sim.Solid, "dashed again without landing"); }
                sim.Set("Grounded", true).Set("VelocityY", 0f).Steps(3);
                sim.Set("Grounded", false).Set("VelocityY", 2.5f).Steps(4);
                Expect(sim.Solid, "no dash on the second jump");
            });

            Case(log, "falling off a ledge is not a jump", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.OnJump, true).Set("VelocityZ", 4f).Steps(5);
                sim.Set("Grounded", false).Set("VelocityY", -3f);
                for (var i = 0; i < 60; i++) { sim.Step(); Expect(!sim.Solid, "dashed while falling"); }
            });

            Case(log, "a standing jump does not dash", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.OnJump, true).Steps(5);
                sim.Set("Grounded", false).Set("VelocityY", 2.5f);
                for (var i = 0; i < 30; i++) { sim.Step(); Expect(!sim.Solid, "dashed from a standstill"); }
            });

            Case(log, "crouching ends a dash at once", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.OnJump, true).Set("VelocityZ", 4f).Set("WN/Dash/Z", 4f).Steps(5);
                sim.Set("Grounded", false).Set("VelocityY", 2.5f).Steps(5);
                Expect(sim.Solid, "no dash");
                sim.Set("Upright", 0.3f).Steps(2);
                Expect(!sim.Solid && !sim.Frozen, "still pushing while crouched");
            });

            Case(log, "switching off ends a dash at once", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.OnJump, true).Set("VelocityZ", 4f).Set("WN/Dash/Z", 4f).Steps(5);
                sim.Set("Grounded", false).Set("VelocityY", 2.5f).Steps(5);
                Expect(sim.Solid, "no dash");
                sim.Set(DashBuild.OnJump, false).Steps(2);
                Expect(!sim.Solid && !sim.Frozen, "still pushing after switching off");
            });

            Case(log, "sitting stops everything", sim =>
            {
                sim.Set("IsLocal", true).Set("Seated", true).Set(DashBuild.Hold, true).Set("VelocityZ", 4f);
                for (var i = 0; i < 60; i++) { sim.Step(); Expect(!sim.Solid, "dashed while seated"); }
            });

            Case(log, "holding dashes again and again; letting go stops at once", sim =>
            {
                sim.Set("IsLocal", true).Set("WN/Dash/X", 3f).Set("WN/Dash/Z", 0f).Steps(3);
                sim.Set(DashBuild.Hold, true).Set("VelocityX", 3f);
                var solid = 0;
                for (var i = 0; i < 180; i++) { sim.Step(); if (sim.Solid) solid++; }
                log.AppendLine($"    held two seconds: pushing {solid * 100 / 180}% of frames; wall at x {sim.Wall.x:0.00}");
                Expect(solid > 150, "held dash pushes only " + solid + " of 180 frames");
                sim.Set(DashBuild.Hold, false).Steps(2);
                Expect(!sim.Solid && !sim.Frozen, "still pushing after letting go");
                for (var i = 0; i < 60; i++) { sim.Step(); Expect(!sim.Solid, "pushed again after letting go"); }
            });

            Case(log, "the dial sets the speed", sim =>
            {
                sim.Set("IsLocal", true).Set(DashBuild.Speed, 1f).Set("WN/Dash/X", 0f).Set("WN/Dash/Z", 1f).Steps(3);
                sim.Set(DashBuild.Hold, true).Steps(4);
                var z0 = sim.Wall.z;
                sim.Steps(9);
                var speed = (sim.Wall.z - z0) / (9 * Frame);
                log.AppendLine($"    dial at 1: {speed:0.00} m/s");
                Expect(Mathf.Abs(speed - DashBuild.FastestSpeed) < 1f, "fastest speed " + speed);
            });

            Debug.Log("[locomotion] Dash check passed.\n" + log);
        }

        private static void Case(StringBuilder log, string name, Action<Sim> body)
        {
            using (var sim = new Sim())
            {
                try { body(sim); }
                catch (Exception e) { throw new InvalidOperationException("Dash check: " + name + ": " + e.Message, e); }
            }

            log.AppendLine("  ok: " + name);
        }

        private static void Expect(bool condition, string failure)
        {
            if (!condition) throw new InvalidOperationException(failure);
        }

        private sealed class Sim : IDisposable
        {
            private readonly GameObject _root;
            private readonly PlayableGraph _graph;
            private readonly AnimatorControllerPlayable _playable;
            private readonly AnimatorController _controller;
            private readonly Transform _wall;
            private readonly CapsuleCollider _collider;
            private readonly VRCParentConstraint _anchor;

            public Sim()
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DashBuild.Prefab);
                _controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Packages/net.wirenook.locomotion/Generated/dash-fx.controller");
                if (prefab == null || _controller == null) throw new InvalidOperationException("Rebuild the dash first.");
                _root = UnityEngine.Object.Instantiate(prefab);
                _root.hideFlags = HideFlags.HideAndDontSave;
                _wall = _root.transform.Find("Anchor/Wall");
                _collider = _wall.GetComponent<CapsuleCollider>();
                _anchor = _root.transform.Find("Anchor").GetComponent<VRCParentConstraint>();
                var animator = _root.AddComponent<Animator>();
                _graph = PlayableGraph.Create("Dash check");
                _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                _playable = AnimatorControllerPlayable.Create(_graph, _controller);
                var output = AnimationPlayableOutput.Create(_graph, "Animation", animator);
                output.SetSourcePlayable(_playable);
                _graph.Play();
                Step();
            }

            public bool Solid => _collider.enabled;
            public bool Frozen => _anchor.FreezeToWorld;
            public Vector3 Wall => _wall.localPosition;

            public Sim Set(string name, float value)
            {
                _playable.SetFloat(name, value);
                return this;
            }

            public Sim Set(string name, bool value)
            {
                _playable.SetBool(name, value);
                return this;
            }

            public void Step()
            {
                _graph.Evaluate(Frame);
            }

            public Sim Steps(int count)
            {
                for (var i = 0; i < count; i++) Step();
                return this;
            }

            public void Dispose()
            {
                if (_graph.IsValid()) _graph.Destroy();
                UnityEngine.Object.DestroyImmediate(_root);
            }
        }
    }
}
