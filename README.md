# Wirenook Locomotion

Procedural walking and running for VRChat avatars. A parametric model of a
biped's gait is baked into humanoid animation clips, and two generated animator
controllers replace VRChat's default locomotion with them: the Base layer plays
the gaits, turning the feet round with the body as it turns, and the Additive
layer leans the body into acceleration and turns, the head first and the hips
last. The
same model crouches, and gives the body a shape for jumping, falling and
landing, so that only lying prone is left to VRChat's own animation.

"Weighty" is a set of numbers here, not a mood. The pelvis sinks into each step
and rises over the planted leg, the knee gives after the heel lands, the upper
body trails the pelvis, stride and cadence follow speed the way a person's do,
and a smoothed copy of the velocity makes the body lean when it speeds up and
rock back when it stops.

Package: `Packages/net.wirenook.locomotion` (`net.wirenook.locomotion`).
Requires the VRChat Avatars SDK 3.10.6+, Modular Avatar 1.18.7+ and
`net.wirenook.assets` 0.1.0+.

## Use

1. Drag `Prefabs/Wirenook Locomotion.prefab` into the avatar, anywhere under
   its root. At build time Modular Avatar replaces the avatar's Base and
   Additive playable layers with the generated controllers. Nothing else on the
   avatar changes; there are no expression parameters, menu entries or synced
   bits.
2. Turn on **Force Locomotion Animations** on the avatar descriptor if the
   gaits should keep playing while moving in full-body tracking. The
   controllers never switch tracking off to make that happen.

The prefab ships with a bake made on the robot from the VRChat SDK's samples
(leg 0.83 m). Humanoid clips are retargeted by Unity, so it works on any
humanoid, but stride length then scales with the avatar's size while the
world's speeds do not: on an avatar much larger or smaller than the robot the
feet slide in proportion. To fit an avatar:

- select its prefab and run **Tools > Wirenook > Locomotion > Bake For Selected
  Avatar**, or call
  `Wirenook.Locomotion.Editor.LocomotionBuild.BakeFor(avatarPrefabAssetPath, outputFolder)`.

  The output folder receives `Locomotion Base.controller`,
  `Locomotion Additive.controller`, a `Wirenook Locomotion.prefab` that installs
  them, and `Gait Profile.asset`, a copy of the style used. Use that prefab
  instead of the shipped one. Edit the profile and bake again to restyle that
  avatar alone.

To choose a style for an avatar by wearing it:

- **Bake Every Style For Selected Avatar**, or
  `LocomotionBuild.BakeStyles(avatarPrefabAssetPath, outputFolder)`, bakes
  every named style (see [Styles](#styles)) for that avatar into one pair of
  controllers and writes a `Wirenook Locomotion Styles.prefab` that installs
  them with a **Walk style** menu: one switch per style, one synced integer
  (eight bits). Put it on the avatar in place of the locomotion prefab, not
  beside it, and switch between the styles in game. Each switch has an icon
  named for its style (`gait-bouncy`, `gait-dainty`, ...; a new style needs
  one in `net.wirenook.assets`). `LocomotionBuild.StylesMenu(outputFolder)`
  lays the menu out again on what is already baked.

  It is a tool for choosing, not something to keep on an avatar: the Base
  controller holds every style's clips, about 15 MB of text apiece.
- `LocomotionBuild.BakeForInStyle(avatarPrefabAssetPath, outputFolder, "Sway")`
  then makes the one chosen that avatar's own: it sets the folder's
  `Gait Profile.asset` to the style and bakes it as `BakeFor` does.

Other entry points, also under **Tools > Wirenook > Locomotion**:

- `LocomotionBuild.Rebuild()` regenerates the shipped bake, controllers and
  prefab from `Profiles/Weighty Gait.asset`. The prefab is edited in place, so
  its GUID and component ids are stable.
- `LocomotionBuild.Verify()` runs every check described under
  [Verification](#verification) against the shipped bake and returns the report.

## Also in the package

Four more drop-in prefabs. Each is independent of the gaits and of the
others.

| Prefab | What it does | Synced bits | Rank cost |
| --- | --- | --- | --- |
| `Wirenook Flight` | A cloud under the feet to stand on in mid-air (see `Editor/FlightBuild.cs`), and, in every Base controller this package writes, a body that flies while it is on (see [Flying](#flying)). PC only. | 1 | 1 collider, 1 constraint |
| `Wirenook Dash` | Bursts of speed: a jump while moving, or a held menu button, carries you along at up to six times running speed (see [Dash](#dash)). PC only. | 0 | 1 collider, 1 constraint |
| `Wirenook Stepladder` | A ladder that comes out under your feet when you have lifted yourself off the floor by moving your play space: under the lower foot, or under the hips of someone sitting with trackers on. | 4 | 12 constraints, 9 bones |
| `Wirenook Nap` | While you are away (VRChat's AFK, or the "AFK" switch it adds to the menu) the avatar stands asleep, nodding off, with Zs rising from its head, instead of VRChat's kneel. | 1 | 3 bones on PC; nothing on Android and iOS |

### Stepladder

VRChat keeps an avatar's root on the ground under the player while tracking
carries the body wherever the headset is, so someone who has dragged their
play space up half a metre is seen hovering. The ladder fills the gap: a
base on the ground under the feet, a platform under the soles, and seven
steps spread evenly between.

Nothing about its shape is animated or synced. Each step is held by a
position constraint at a fixed share of the way from the base to the
platform, both of which follow the feet as each viewer sees them, so it is
the right height on every client by construction. It reaches 2.9 m; lower
than that the lengths of rail overlap, which a flat colour hides, and the
lowest length runs into the floor.

Whether the wearer is up there is one synced bit, and the wearer's client
decides it. A contact on the ground under each ankle reads how high it is
(the sender-position output of SDK 3.10.6). The bit goes on once both
soles have been more than 0.30 m up for 0.4 s, with the player grounded
and not seated, so hops and chairs do not count; it goes off when either
is below 0.18 m. That is the height of the lower sole, said as two
conditions, since an animator cannot take the lower of two numbers. The gap between the two
heights keeps it from flickering at the edge, and deciding in one place
keeps every viewer in agreement. The menu's "Stepladder" switch (on by
default) is a second synced bit, and the ladder is out while both are on.

The walk goes by the same two bits (`LocomotionControllers`, on an avatar
that has both). On the ladder nothing walks: a thumbstick up there moves
the ladder under the wearer, who stands on it as they are. With the switch
off there is no ladder, and a wearer who travels up there flies, in the
flight's own shapes, from 0.5 m/s over the ground until they are slower
than 0.15 m/s, when they stand in the air again. Neither has been seen in
a client.

**Under the lower foot.** The platform stands midway between the ankles,
at the height of the lower one less an ankle's height. A constraint cannot
take the lower of two heights (the average of the two is what it used to
stand at, which left it in the air under the foot that was down and
looked as if it followed the one that was up), so the wearer's client
reads each ankle's height with a contact, subtracts one from the other in
a blend tree, and says which is lower in a synced bit; everyone's copy
moves the weight of a height-only constraint from one ankle to the other
over 0.15 s. A foot has to be 3 cm lower than the other to take the
platform, so it does not shuffle under someone standing level.

**Under the hips of someone sitting.** With trackers on the hips and feet
(`TrackingType` 6), someone who sits down, on a chair or on the floor, has
the platform under their hips, 10 cm below the hip bone, where a seat
would be, and their feet hang where they like. A second synced bit says
so, and everyone's copy moves the platform between the two places over
0.3 s. Sitting is told from the thighs alone, by a measure that does not
depend on how long the avatar's legs are: each thigh carries a point 15 cm
down and 15 cm forward of the hip joint as the leg hangs, which is level
with the joint exactly when the thigh is halfway between hanging and
level. Four contacts read the two points and the two joints, a blend tree
adds the differences, and above halfway (by about six degrees a leg, held
for 0.3 s so a high step does not count) is sitting. One knee lifted high
with the other leg straight comes to nought and changes nothing. Without
leg trackers the legs are VRChat's guess from the height of the head, and
the platform stays under the feet.

Whether the ladder is out goes by the feet either way: sitting down on a
real chair with your feet on the real floor does not bring it out.

All of the reading is done with local-only contacts on the wearer's
client, which cost no rank: four for the ankles and eight for the thighs.
The thighs' eight are left out of Android and iOS builds
(`WirenookPcOnly`). An avatar there with more than sixteen contacts has
every dynamic component taken off it, and whether local-only ones count
towards that is not something the SDK says, so the ladder keeps to four.
Someone wearing the ladder on Android or iOS has it under the lower foot
and never under the hips; someone watching from there sees a PC wearer's
ladder go under the hips all the same, since the bit is the wearer's to
send. (A first build of the two rules read fourteen contacts on every
platform, with one more pair under the platform itself; the avatars that
carry the ladder with other contacts failed their mobile check with
twenty-six, and the pair was found to say nothing the ankles do not.) A
contact reaches 3 m, so above about 2 m off the floor the thighs go unread
and the platform stays as it was.

The model is skinned and joins the avatar's mesh, so it costs no mesh or
material slot. The price is that a merged mesh is culled by the avatar's
own bounds: the foot of a tall ladder can blink out for a viewer who can
see it but not the wearer above it.

### Nap

`NapCycle` (in `Runtime/Core`, beside the gaits) is the pose: the ordinary
stand let go, with the chest slumped, the arms hanging plumb, the head
forward and to one side, three slow breaths to a loop and the head sinking
until it is caught with a small start. It is baked like the gaits and has
the same kind of tests.

It starts on either of two things: VRChat's own `AFK`, or the "AFK" switch
the prefab adds to the menu (`WN/Away`, one synced bit, the same switch the
other ways of being away use; see `WirenookAway` in `net.wirenook.assets`).

It goes into the Action playable layer as a layer added on top of whatever
is there, which for most avatars is VRChat's default, on a layer whose
weight is faded up while the wearer is away and down after. At weight zero
it changes nothing, so emotes play as before. VRChat's default raises the
Action layer and hands the body from tracking to animation for its own AFK
and for nothing else, so the nap does both itself as well, for the switch,
and does them again every two seconds while it lasts: VRChat hands the
body back when its own AFK ends, whatever the switch says.

The Zs are a small model on the head, switched by the same two flags. They
are left out of Android and iOS builds, where the nap is an animation and
nothing more.

While it naps the prefab holds the animator parameter `WN/Asleep` at one
(`WirenookSignals.Asleep`), from an animation, so on every client and with
no synced bit. An avatar's own animator can declare it as a float and
close its eyes by it; where nothing naps it rests at nought.

The nap is one of three ways of being away, with the crash and the
vanishing of `net.wirenook.party-tricks`. The prefab is marked with its
flavour (`WirenookAfk`), and an avatar whose root names another
(`WirenookAfkChoice`) is built without it.

## The gait model

The model lives in `Runtime/Core/`, has no Unity dependency and is unit-tested
with plain `dotnet`. `GaitCycle` takes body proportions, a `GaitProfile` (the
style) and a `GaitRequest` (ground speed in m/s and a direction of travel
relative to where the body faces) and returns, for any phase of the cycle, a
pose in root space: pelvis position and rotation, ankle position and foot
rotation for both feet, chest and head orientation and arm angles. Phase 0 is
the left foot landing; the right foot runs half a cycle behind.

- **Regime and rhythm** (`GaitTiming`). Speed is made dimensionless as
  v / sqrt(g × leg length), so the same number means the same gait at any body
  size. Below `WalkRunTransition` the gait is a walk (each foot down more than
  half the cycle, so both are down twice per stride); above it a run (less than
  half, so there are two flight phases). Stride length follows a power law in
  speed: about the square root when walking, steeper when running, where
  cadence is nearly constant. A runner's foot is down for a fixed sweep of the
  leg, so its share of the cycle falls as speed rises.
- **Feet.** Each foot is planted for its share of the cycle. While planted, the
  point of the sole it rolls on (heel, whole sole, then ball) moves back through
  root space at exactly the root's velocity, so it does not slide; the ankle
  arcs over that point as the foot rolls. In swing a point of the sole is
  carried from where the foot left to where it lands, starting and ending at
  rest over the ground, and lifted on an arch that clears the ground whatever
  the foot's pitch.
- **Direction.** Each foot keeps to its own track, a line parallel to the
  travel direction, so strafing and backpedalling come from the same model and
  the feet cannot collide. The pelvis and feet turn part of the way toward the
  travel direction (`HipTurn`) and the chest keeps facing forward. Moving
  backward the ball of the foot lands first.
- **Pelvis height.** With the feet fixed, the model computes how high the legs
  allow the pelvis at each instant. A walker's pelvis follows the smooth part of
  that ceiling, which is the vault over each planted leg, less a sag that the
  body's weight adds after each heel strike (`LoadingDrop`, `LoadingDelay`); the
  knee bends by whatever that takes. A runner's pelvis follows the path of a
  bouncing mass: a half-sine of leg force on the ground, free fall in the air.
  Either way the legs never have to stretch past straight.
- **Upper body.** The chest counter-rotates against the pelvis and leans with
  speed; the head keeps its heading; arms swing against the legs. All of it runs
  `UpperBodyLag` behind the pelvis.
- **Turning** (`GaitRequest.TurnRate`). A steady turn is a cycle like any other
  seen from the root, which turns with the body: the root keeps its velocity in
  its own frame while that frame turns, so it goes round an arc. A planted foot
  stays put on the ground, which from the root means it goes round the centre
  of the turn while the body goes round it in the world. That one rule makes
  the step on the inside of the turn shorter and the one on the outside longer,
  in proportion to their distance from the centre, sets each foot down turned
  into the arc and lifts it turned out of it, half a stance's turn either way.
  A swinging foot goes from rest to rest over the ground, from where it left
  to where it will land, carried round with the root. With no speed the same
  rule is small steps round on the spot. A slow walk or a turn on the spot
  would otherwise keep a foot down while the body swung a right angle round
  it; people step more often instead, so a cycle turns at most 80° (about 40°
  a step), and the cycle shortens to keep to that. Without a turn the cycle is
  exactly the straight one.
- **Legs.** `TwoBoneIk` places the knee analytically from hip, ankle and a pole
  direction, and clamps unreachable targets to the nearest reachable point.

`StandingCycle` is the idle: weight shifts from one foot to the other and back
over one loop, with two breaths. `Posture.Stand` gives the static leaning poses
the Additive layer blends.

- **Crouching.** `GaitCycle` and `StandingCycle` both take a `crouched` flag,
  and the result is the same gait held low: the pelvis comes down by
  `CrouchDepth`, the hips go back and the chest forward by `CrouchLean` to
  stay over the feet, the knees part, the steps shorten to four fifths, and
  the pelvis is carried nearly level where an upright walker vaults over each
  straight leg. The hands are carried bent in front and swing half as far.
  The constants that are not style are in `Crouching`. Feet are planted and
  swung exactly as upright, so every guarantee about them still holds.
- **The air.** `AirCycle` is a held shape for each of three moments, with the
  limbs working a little so it is not a statue: going up (stretched, one knee
  ahead, toes pointed), coming down (legs gathering, arms out by `AirReach`)
  and a long drop (knees up and apart, arms about twice as wide, the chest
  tipped to see the ground). The pelvis stays at standing height and the legs
  are drawn up under it, because the avatar's root travels with the body.
- **Landing.** `LandingCycle` plays once: the knees take the fall by
  `LandingGive`, the hips go back and the chest forward, and the body stands
  up again. A hard landing sinks 2.6 times as deep, stays down a moment and
  takes 0.9 s where a soft one takes 0.4 s.

### Style parameters

All are fields of `GaitProfile`, edited on a `GaitProfileAsset`
(**Create > Wirenook > Locomotion > Gait Profile**). Fractions are of the named
body length, so a profile carries over between body sizes.

| Parameter | Unit | Range | Default | Effect |
| --- | --- | --- | --- | --- |
| `Weight` | unitless | 0 to 2 | 1 | Master scale. Multiplies loading drop and delay, pelvis sway, list and surge, upper-body lag and crouch, and lengthens ground contact. 0 is a purely geometric gait. |
| `LoadingDrop` | fraction of leg length | 0 to 0.05 | 0.02 | Extra sink of the pelvis after heel strike; this is what bends the loaded knee. |
| `LoadingDelay` | fraction of a step | 0.05 to 0.3 | 0.16 | How long after heel strike the sink bottoms out. |
| `Crouch` | fraction of leg length | 0 to 0.1 | 0.005 | Lowers the whole pelvis path so the knees never lock. |
| `UpperBodyLag` | fraction of a cycle | 0 to 0.15 | 0.05 | How far chest, head and arms trail the pelvis. |
| `PelvisSway` | fraction of hip width | 0 to 0.5 | 0.25 | Sideways travel toward the supporting foot at a crawl; narrows with speed. |
| `PelvisList` | degrees | 0 to 10 | 4 | Drop of the hip on the swinging side. |
| `PelvisYaw` | degrees | 0 to 12 | 5 | Pelvis rotation with the stride when a step is one leg long; scales with step length. |
| `Surge` | fraction of leg length | 0 to 0.03 | 0.012 | Fore-aft surge as each step brakes and pushes. |
| `RunBounce` | unitless | 0.5 to 1.5 | 1 | Vertical travel of a run relative to the ballistic bounce. |
| `StrideScale` | unitless | 0.7 to 1.3 | 1 | Multiplies stride length; cadence compensates. |
| `WalkRunTransition` | dimensionless speed | 0.6 to 1 | 0.8 | Where walking becomes running; 0.8 is about 2.3 m/s for an adult. |
| `LateralStride` | unitless | 0.4 to 1 | 0.6 | Stride length sideways relative to forward. |
| `BackwardStride` | unitless | 0.5 to 1 | 0.75 | Stride length backward relative to forward. |
| `HipTurn` | share of travel angle | 0 to 0.8 | 0.45 | How far pelvis and feet turn toward the travel direction. |
| `StepWidth` | fraction of hip width | 0 to 1.5 | 0.6 | Distance between the feet's tracks. |
| `StepHeight` | fraction of leg length | 0.02 to 0.2 | 0.06 | Ground clearance of the swinging foot when walking; runs lift higher. |
| `ToeOut` | degrees | -5 to 20 | 6 | Outward turn of each foot. |
| `HeelStrikeAngle` | degrees | 0 to 30 | 18 | Toe-up angle as the heel lands. |
| `ToeOffAngle` | degrees | 20 to 70 | 60 | Heel-up angle as the toes leave. |
| `SpineCounterRotation` | multiple of pelvis yaw | 0 to 1.5 | 0.7 | Chest rotation against the pelvis. |
| `ForwardLean` | degrees per unit of dimensionless speed | 0 to 12 | 5 | Lean into the travel direction; about 3° at a brisk walk, 10° at a sprint. |
| `ArmSwing` | degrees | 0 to 40 | 22 | Shoulder swing each way at a brisk walk; grows with speed. |
| `ArmSpread` | degrees | 0 to 25 | 8 | How far the arms hang from the body. |
| `RunElbowBend` | degrees | 30 to 110 | 80 | Elbow bend carried while running. |
| `CrouchDepth` | fraction of leg length | 0.2 to 0.5 | 0.36 | How far the pelvis comes down in a crouch. Not `Crouch`, which only keeps upright knees from locking. |
| `CrouchLean` | degrees | 0 to 45 | 26 | How far the chest tips forward over the knees in a crouch; landings scale with it. |
| `AirReach` | degrees | 0 to 60 | 30 | How far the arms go out for balance while falling; a long drop about doubles it, and the chest tips with them. |
| `LandingGive` | fraction of leg length | 0.05 to 0.2 | 0.12 | How far the knees give on a soft landing; a hard one sinks 2.6 times as deep. |
| `IdlePeriod` | seconds | 4 to 16 | 8 | Length of the idle loop. |
| `IdleSway` | fraction of hip width | 0 to 0.4 | 0.12 | Pelvis travel toward each foot while idling. |
| `BreathDepth` | degrees | 0 to 4 | 1.5 | Chest rise per breath. |
| `InertiaTime` | seconds | 0.1 to 0.8 | 0.3 | Time constant of the smoothed velocity. |
| `AccelerationLean` | degrees per m/s | 0 to 5 | 2.5 | Lean per m/s of difference between actual and smoothed velocity. |
| `MaxLean` | degrees | 0 to 20 | 12 | Cap on that lean. |
| `TurnBank` | degrees | 0 to 15 | 6 | Bank at `TurnBankRate` while moving at `TurnBankSpeed` or faster. |
| `TurnBankRate` | degrees per second | 60 to 360 | 180 | Turn rate that gives the full bank. |
| `TurnBankSpeed` | m/s | 1 to 8 | 4 | Forward speed at which banking reaches full strength. |
| `TurnLookAhead` | degrees | 0 to 30 | 14 | How far the head turns ahead of the body into a turn at `TurnBankRate`. None with head and hands tracked. |
| `TurnChestLead` | degrees | 0 to 15 | 5 | How far the chest turns ahead of the body into the same turn. |
| `TurnHipsLag` | degrees | 0 to 15 | 7 | How far the hips trail the body in the same turn. |
| `HeadFollowTime` | seconds | 0.05 to 0.3 | 0.12 | How long the head takes to follow a change of turn. The chest takes `InertiaTime`. |
| `HipsFollowTime` | seconds | 0.3 to 1 | 0.5 | How long the hips take to follow a change of turn. |

The asset also holds **Measure Body**. When on, leg length, thigh share, hip
width, foot length and ankle height are measured from the rig's T-pose. When
off, the values on the asset are used and the result is scaled to the rig by
leg length.

### Styles

`GaitStyles.All` names six profiles to start from. Each is the default with a
handful of numbers changed, all inside the ranges above, and the tests hold
every one to the same guarantees as the default. They are what
`BakeStyles` puts behind the Walk style menu.

| Style | What it looks like | What it changes |
| --- | --- | --- |
| Weighty | The body sinks into each step and the upper body trails it. | Nothing: it is the default. |
| Light | Quick and upright; the feet come off the ground easily. | `Weight` 0.6, less loading drop, sway and lag, higher steps, more arm swing, a faster and smaller lean. |
| Sway | From the hips: feet nearly in one line, the pelvis swinging and the shoulders answering. | Pelvis sway, list and yaw up by half or more, `StepWidth` 0.25, more counter-rotation, arms held wider. |
| Bouncy | Springs off every step: high feet, a deep give at the knee, a run that leaves the ground. | `StepHeight` 0.11, `LoadingDrop` 0.035, `RunBounce` 1.35, `ToeOffAngle` 68, more arm swing, wider in the air. |
| Swagger | Long strides on a wide stance, toes out, arms held off the body. | `Weight` 1.35, `StrideScale` 1.1, `StepWidth` 1, `ToeOut` 13, more lag and pelvis yaw. |
| Dainty | Small neat steps on a narrow track, feet low, elbows in. | `StrideScale` 0.84, `StepWidth` 0.3, `ToeOut` 2, lower steps, a flatter foot roll, less arm swing. |

## Motions of your own

`CustomLocomotion` (`Editor/CustomLocomotion.cs`) is for a body that
should not walk like a person. It takes motions the caller wrote, as
`IPoseCycle`s that return a `GaitPose` (a pelvis, two feet, a chest, a
head and two arms, in the space the avatar's root moves through), and
does the rest of what the package does for its own walk: bakes them into
humanoid clips on a rig, lays them out over `VelocityX` and `VelocityZ`,
and puts them in the same state machine, with the same prefab to install
it. A set names a motion for standing, any number of moving ones with the
velocity each is for, the same crouched, three for the air and two
landings; optionally one for lying down (without it, VRChat's crawl, or
its still pose at any speed) and a fidget to lay over standing still at a
desktop.

What it leaves out is what makes the package's walk a person's: the gait
model, the cadence that rises with speed, the lean of the Additive layer,
and the checks that hold a bake to them. It keeps the checks that are true
of any motion: that sampled feet are where the motion put them, that
nothing goes through the ground, that a planted foot does not creep, that
`Upright`, `Grounded` and `VelocityY` move the state machine as VRChat's
default does. `net.wirenook.bot` in
[cass-avatar](https://github.com/CassidyPrather/cass-avatar) is the one
user so far.

## What is generated

`LocomotionBuild` bakes by posing a copy of the rig's skeleton at each sample
(pelvis from the model, legs from the IK solution, spine, head and arms from
the model's angles), reading the pose back through `HumanPoseHandler` and
writing humanoid curves: `RootT.*`, `RootQ.*` and the muscles of the spine,
neck, head, arms to the wrists and legs. Fingers, eyes and jaw are not keyed.
Keys are reduced to the fewest that reproduce every sample within 0.002 of a
muscle's range.

Clips, each baked twice (see [VR](#vr)):

- idle;
- stroll at 0.7 m/s forward, backward, right, and the diagonals (0.5, 0.5) and
  (0.5, -0.5); amble at 1.2 m/s forward, backward and right;
- walk at 2 m/s forward, backward, right, and the diagonals (2, 2) and (2, -2);
- jog at 3 m/s forward and backward, and the diagonal (2, 3);
- run at 4 m/s forward, backward, right, and the diagonals (2, 4) and (2, -4);
- sprint at 6 m/s forward;
- crouched: an idle, a creep at 0.6 m/s forward, 1.25 m/s forward, backward,
  right and the diagonals (1.25, 1.25) and (1.25, -1.25), and 2 m/s forward;
- three loops for the air (rising, falling, a long drop) and two landings
  that play once;
- turning right at 90°/s at 0.7, 2, 3, 4 and 6 m/s forward, and (on the
  desktop set only) on the spot;
- ten standing poses for the lean: neutral, forward, back, left, right, bank
  left, bank right, and the follow-through into a turn to the right of the
  head, the chest and the hips, each on its own.

That is 129 clips, eleven of them the turning gaits. The clips are stored
inside the two generated controllers, about 21 MB of text between them.

Only going ahead turns its feet. The backward and sideways samples are used
as they are in a turn, which makes a turn while strafing look like a strafe;
the samples ahead are the ones a turn is taken at, and leaving the rest out
keeps the cost to eleven clips a style. Turning left is turning right mirrored
and played half a cycle later, as leftward travel is. A wearer in a headset
who turns round where they stand is turned by their own body, and VRChat steps
the avatar's feet round for them, so the tracked set has no turn on the spot:
its idle stays still.

Leftward travel uses the rightward clips mirrored and offset half a cycle,
which the model's symmetry makes exact. The walk and run speeds are VRChat's
defaults, and (2, 4) is what a desktop player produces running diagonally,
because the strafe speed caps sideways motion.

A thumbstick produces every speed between, and a blend tree only gets the
speed right at its samples: between two of them it mixes their stride lengths
and their cadences each in a straight line, and the product of those is not
one. So the samples are closest where stride and cadence change fastest with
speed (below a walk) and where two different gaits meet (3 m/s, between a
walk and a run).

### Base controller

Parameters: `VelocityX`, `VelocityY`, `VelocityZ`, `AngularY`, `Upright`,
`Grounded`, `Seated`, `AFK` (VRChat built-ins), `VRMode` and `TrackingType`
declared as floats so they can drive blend trees, and `Cadence`, `Turning` and
the clock's three under `Wirenook/Locomotion/`, which the controller computes.

- **Locomotion** has the states and thresholds of VRChat's default controller.
  Standing and Crouching are 2D freeform directional blend trees on
  `VelocityX` / `VelocityZ` with each clip at the velocity it was baked for.
  Standing is three of them on a 1D tree over `Turning`: turning left at
  -90°/s, going straight at 0, turning right at 90°/s. The turning ones are the
  straight one with the gaits ahead (and the idle, on the desktop) swapped for
  their turning copies. With hips or feet tracked (`TrackingType` above 3) it
  is the straight one alone; see [Limits](#limits) for why.
  Prone is VRChat's tree of `proxy_*` clips. In a headset (`VRMode` 1)
  Crouching is the crouch held still and Prone is lying still: down low
  there the wearer is sitting or kneeling on a real floor, a thumbstick
  shifts them a little, and they slide as they are. `Upright` switches between them
  (below 0.68 to crouch, below 0.41 to go prone, above 0.43 and 0.7 to come
  back). SmallHop and RestoreToHop play the rising shape, Short Fall the
  falling one, LongFall the long drop, QuickLand and HardLand the two
  landings, and RestoreTracking a still stand; they are driven by `Grounded`
  and `VelocityY` as in the default. The default's jump-and-fall sub-state
  machine is flattened into the layer.

  One thing differs from the default. It leaves RestoreTracking by an exit
  time of zero, which works because its clip has no length. A clip with a
  length would have passed any exit time while the state was still fading
  in, and would then hold a still pose for a whole loop; here that
  transition has a condition that is always true instead.
- With several styles (`BakeStyles`) every state's motion is a 1D blend tree
  over `Wirenook/Locomotion/Style`, declared as a float like `VRMode`, with
  one style at each whole number. The menu's parameter is an integer; VRChat
  converts a parameter to the type the animator declares, as its
  documentation of mismatched parameter types says. At a whole number such a tree plays exactly
  one child, so styles never mix; changing style switches without a fade.
- **Cadence** sets a playback-speed multiplier for Standing: 1 inside the
  fastest baked speeds (6 m/s ahead, 4 m/s back and sideways), rising in
  proportion beyond them, up to 4×. Blend trees do not extrapolate; this is
  what keeps the feet on the ground in worlds that raise the speed limits.
- **Clock** and **Turning** move `Turning` toward `AngularY` over
  `InertiaTime`, as the Additive controller's Inertia does (below), in this
  controller's own copy: a parameter a controller works out for itself is its
  alone. A snap turn is one frame of a large `AngularY`, which this turns into
  a small, short turn of the feet.

The airborne states carry the `VRCAnimatorTrackingControl` settings of
VRChat's default (hips and feet animated during a fall, the hands too
during a long fall, tracking restored on the way out) for all but the head,
which stays tracked throughout. The default hands the head to animation for
a long fall and for both landings. A headset's view stays where the wearer's
head is, so a head that goes where a clip puts it leaves the view inside
the neck and chest, for a second after every drop. Standing, Crouching and
Prone carry none. If the avatar should keep its tracked limbs during falls,
remove the `Track(...)` calls in `LocomotionControllers.BuildLocomotionLayer`.

Three states are not the default's. Flying is entered by the flight's
switch, or by travelling on a lifted play space with no stepladder (see
Stepladder). Sitting plays `proxy_sit` while the stepladder's watch says the
wearer is sitting on something real, which it can only say with trackers on
the hips and feet: their legs are their own until a thumbstick moves them,
when VRChat gives the legs to this layer, and they slide in a seat's pose
instead of walking. And the standing and crouched gaits give way to
standing still on the ladder.

### Additive controller

Parameters: `VelocityX`, `VelocityZ`, `AngularY`, `VRMode`, `TrackingType`
(built-ins) and eleven computed ones under `Wirenook/Locomotion/`. The computed
parameters are not in any expression parameter list: they are not synced, and
every client derives them from the built-ins it already has.

- **Clock** plays a clip that ramps a parameter from 0 to 10 seconds and loops.
- **Inertia** is a direct blend tree that, every frame, measures the frame time
  (the clock minus last frame's copy of it), moves `SmoothX`, `SmoothZ` and
  `SmoothTurn` toward `VelocityX`, `VelocityZ` and `AngularY` by
  frame time / `InertiaTime` of the remaining distance, and writes the
  differences `PushX` and `PushZ` between raw and smoothed velocity.
- **Lean** (additive) blends the leaning poses on `PushX` / `PushZ`: the body
  leans the way it is accelerating and returns as the smoothed velocity
  catches up, which after a stop reads as rocking back and settling.
- **Bank** (additive) blends the banking poses on `SmoothTurn` and `SmoothZ`,
  in proportion to turn rate times forward speed.
- **Follow head**, **Follow chest** and **Follow hips** (additive) are the
  follow-through. Each blends its part's pose on its own copy of the turn
  rate, smoothed over its own time: `FollowHead` over `HeadFollowTime`,
  `SmoothTurn` over `InertiaTime`, `FollowHips` over `HipsFollowTime`. The
  head and chest turn into the turn and the hips trail it, each in proportion
  to its copy, so a turn that starts starts at the head and one that stops
  ends at the hips, still coming round after the rest has stopped. Each pose
  turns its part in root space and nothing else (`Posture.Turned`), so the
  three add up: turning the chest leaves the head looking where it was.

The lean is in the Additive playable layer because that is where VRChat mixes
additive humanoid motion over Base. Each lean clip names the neutral pose as
its additive reference, so only the difference is applied.

Parameter smoothing done with a fixed blend share per frame has a time
constant that depends on frame rate. Measuring the frame time and taking
frame time / time constant instead is one Euler step of the filter per frame:
the time constant holds to first order at any frame rate, the share is capped
at 1 when a frame is longer than the time constant, and the single frame in
which the clock wraps holds the previous value. In the simulation, one time
constant after a 4 m/s step, the smoothed velocity is within 0.13 m/s of the
ideal filter at every frame rate tried from 20 to 144 fps.

### VR

In VR the head and hands follow the player, and in full-body tracking the hips
and feet do too; animated upper-body motion fights that.

- Base picks its clip set with `VRMode`. On desktop it plays the full gaits.
  In VR it plays a second set baked with `GaitProfile.ForTrackedUpperBody()`:
  the same footfalls and the same hips, no arm swing, lean or breathing, and
  half the chest's turn against the hips. (Until 2026-12-11 the hips had half
  their motion and the chest none, to keep the body exactly under the head
  and hands. Legs walked under a body that did not, and it read as stiff.)
- Lean, Bank and the follow-through have one state per audience. Desktop
  (`VRMode` 0) gets the full lean. Head and hands tracked (`VRMode` 1,
  `TrackingType` 3) gets 60% of it, and no turn of the head, which is the
  wearer's own. Hips or feet tracked (`TrackingType` above 3) gets none.
- The feet turn with the body on the desktop and with head and hands tracked,
  and not with hips or feet tracked, where `AngularY` is not to be trusted
  (see [Limits](#limits)).

All states have Write Defaults on.

## Verification

`scripts/test.sh` runs 71 engine-free tests of the model: periodicity and
continuity, planted feet moving at exactly minus the root velocity, no sole
point below the ground, left and right half a cycle apart and mirrored, stride
over duration equal to the requested speed, double support when walking and
flight when running, legs always reaching their targets, direction handling,
the weight parameters' effects, and the IK solver on reachable, unreachable
and degenerate targets. The crouch is held to the same footing as the upright
walk, and to being lower, leveller and shorter-stepped; the air shapes to
lifted feet within reach and to growing wider from a hop to a long drop; the
landings to sinking once, early, and standing up again. Every named style is
run through all of it, tracked variant included, and checked against the
ranges the profile documents. Turning is held to its own (`TurningTests`): a
planted foot stays on one spot of the ground while the root moves and turns,
to the second order of the step; the inside step is shorter and the outside
one longer, in the ratio of their radii; feet land turned into the arc by
half a stance's turn and leave turned out of it; turning left is turning right
mirrored; a turn on the spot takes small, quick steps under the body; every
style turns at the baked speeds with its feet above the ground and within
reach; and with no turn the cycle is the straight one.

`LocomotionBuild.Verify()` checks the bake in the editor, without play mode:

- **Clips.** Every clip that stands on the ground (gaits upright and
  crouched, idles, landings) is sampled back onto a fresh copy of the rig at 60
  phases between its keys. On the shipped bake the worst ankle is 7.3 mm from
  where the model put it (limit 20 mm), the lowest heel or ball is 2.8 mm below
  the ground (limit 10 mm) and a flat foot creeps at most 5.1 mm over a stance
  (limit 10 mm); a turning clip's flat foot is put back on the ground through
  the turn as well as the travel. The air clips are held to the ankles alone.
  This is also what confirms the curve names and clip settings.
- **Controllers.** The Base and Additive controllers are run in a playable
  graph stacked as VRChat stacks them, with the built-in parameters driven by
  hand. Checked: the blend tree reproduces the model at baked velocities,
  including mirrored and VR sets (7.4 mm), and the crouched tree does the same
  below the crouching threshold (3.3 mm, hips at 63% of standing height);
  planted-foot speed is within 1.8% of ground speed at baked velocities and
  within 11% between them; the cadence
  multiplier is 1.00 inside the baked speeds and 2.00 at twice the fastest;
  posture follows `Upright`, and a jump, a short fall, a long drop and both
  landings follow `Grounded` and `VelocityY` and come back to Standing;
  smoothing is frame-rate independent as above; stopping from 4 m/s rocks the
  pelvis back 80 mm on desktop, 28 mm with head and hands tracked, 0 with the
  body tracked, and returns to rest; banking is proportional to turn rate and
  absent at a standstill; turning right at 90°/s at 2 m/s, a planted foot
  turns in root space at -87°/s, as fast as the body turns but the other way
  (89°/s turning left, -87°/s on the spot, 0.1°/s going straight, 0.2°/s with
  the body tracked); and after a turn starts the head is halfway to where it
  settles (14° into the turn) in 0.10 s, the chest (5°) in 0.23 s and the hips
  (7° behind) in 0.37 s.
- **Install.** The prefab is put on a throwaway avatar and built with Modular
  Avatar; the avatar's Base and Additive layers must come out as the generated
  controllers and still pass the gait and lean checks.

## Limits

- Nothing has been run in the VRChat client. The editor simulation covers what
  Unity alone decides (clips, blend trees, layer mixing, animated parameters).
  It does not cover VRChat's IK, tracking, network-synced velocity on remote
  avatars, or the client's substitution of `proxy_*` clips. In particular:
  - the unit and sign of `AngularY` are assumed to be degrees per second,
    positive turning right. VRChat's documentation of the
    [animator parameters](https://creators.vrchat.com/avatars/animator-parameters/)
    calls it "Angular velocity on the Y axis", a float, and says no more; the
    parameter is among those a
    [feedback post](https://feedback.vrchat.com/avatar-30/p/documentation-undocumented-parameters)
    asks VRChat to document. A report of it
    [sticking in full-body tracking](https://feedback.vrchat.com/avatar-30/p/angulary-parameter-updates-intermittently-in-full-body)
    gives values around 200, which reads as degrees per second and not
    radians. Nothing found states the sign: if a turn to the right is
    negative, set `LocomotionControllers.AngularYRight` to -1, which every
    use of it goes through. Turning at 90°/s on a thumbstick and watching
    which way the feet go settles both;
  - with hips or feet tracked, `AngularY` is only updated while a
    thumbstick moves the wearer, and holds whatever it read last in between,
    or reads 0 standing
    ([one report](https://feedback.vrchat.com/bug-reports/p/angulary-only-updates-during-locomotion-with-fbt-enabled),
    [another](https://feedback.vrchat.com/avatar-30/p/angulary-parameter-updates-intermittently-in-full-body)).
    So the feet do not turn for those wearers. The bank and follow-through
    were already off for them, as their own bodies do it. With head and hands
    tracked it is reported to update all the time;
  - how the reduced VR clip set and the 35% lean feel against real head and
    hand tracking is a judgement nobody has made yet;
  - behaviour with Force Locomotion Animations in full-body tracking is
    untested;
  - the Additive controller relies on animated animator parameters inside the
    Additive playable layer behaving as they do in a plain Unity playable
    graph;
  - how the crouch sits under a tracked head: the pose puts the hips at about
    63% of standing height, whatever height the player's head is really at,
    and whether the air shapes read at the speed a jump really goes by.
- Between baked velocities the blend tree mixes neighbouring gaits, whose
  stride lengths and cadences do not combine into exactly the requested speed.
  The planted foot is up to 11% off ground speed in the worst places measured,
  which are now the diagonals between baked ones: (1.4, 1.4), and (1, 3).
  Straight ahead, behind and sideways it is within 8%, worst at 1 m/s. Below
  0.7 m/s the idle is blended in and the steps are slower than the ground.
- The crouch, the air shapes and the landings are drawn, not derived: where
  the gaits follow from footfalls and the reach of the legs, these are poses
  with numbers chosen by eye on two rigs in the editor. Which air shape plays
  is decided by VRChat's default thresholds, so a jump shows the rising shape
  until it is falling faster than 2 m/s. Lying prone at a desk is still
  VRChat's crawl.
- Changing style with the Walk style menu switches at once, with no fade, and
  the lean, bank and follow-through are the first style's whichever is chosen.
- A turn faster than 90°/s turns the feet no further than one at 90°/s, so
  past it they slide round a little; a desktop mouse turns much faster and
  far less evenly than a thumbstick. A turn while strafing or backing up
  plays the straight gait.
- Beyond the fastest baked speeds the cadence correction is exact straight
  ahead, back and sideways and overestimates by up to a third on fast
  diagonals.
- No foot IK goal curves (`LeftFootT`, `LeftFootQ`, ...) are written, and the
  states leave Foot IK off, as VRChat's default controller does. Unity gives no
  editor-time way to read the goals it would compute, and none was derived. On
  the rig a bake was made for this costs nothing, since the muscle curves put
  the feet where the model did; on a different rig the feet land where Unity's
  retargeting puts them.
- The shipped bake fits the SDK's robot. See [Use](#use) for fitting another
  avatar.
- The gait comes from a kinematic model with a few fitted relations, not from
  motion capture. Toes are a single hinge, the foot has no roll at the ankle,
  and the hands are not posed.

## Flight

`Prefabs/Wirenook Flight.prefab` adds collider flight: a "Flight" switch in
the menu that lets you stand, walk and climb in mid-air. Drag it onto an
avatar like the locomotion prefab; the two are independent. It costs one
synced bit, one constraint and one physics collider (which ranks Good).

Under your feet is an invisible platform with a small cloud drawn on it.
The platform follows you sideways, and its height is either latched in the
world or following your feet. There are no extra controls; it reads
parameters VRChat already provides.

| You | The platform | Result |
| --- | --- | --- |
| Switch Flight on | Latches at the height of your feet | You stop falling and can walk on the spot you are at. |
| Jump | Lets go while you are moving upward, and latches again at the top | Each jump is a step up. |
| Crouch | Is gone while you are crouched | You sink; standing up catches you. |
| Switch Flight off | Is gone | You fall. |

How it is built: the platform is a child of the prefab with a VRChat
Position Constraint that affects the Y axis only. Animating the
constraint's Freeze To World option latches that axis and leaves the other
two following the avatar. The animator (`Generated/flight-fx.controller`)
has five states, Off, Hover, Rise, Sink and a non-solid Hover for everyone
else's copy of your avatar, switched by `VelocityY` (rising faster than
0.6 m/s), `Upright` (below 0.55 sinks, above 0.68 catches) and `IsLocal`.
Only the wearer's own copy has a solid collider.

### Flying

With the switch on, the body flies instead of walking about on its cloud.
The Base controller has one state for it, `Flying`, entered from standing,
crouching, prone, the hop and the short fall as soon as `WN/Flight` is set
(it is a synced expression parameter, so every playable layer has it, and
on an avatar without the flight prefab nothing ever sets it), and left by
switching flight off, sitting down or going away. A jump is a step up and
a crouch lets go of the platform, so neither is a hop, a fall or a landing
while flying: the state stays, and hands tracking back for the ways in
that come from a fall.

What it plays is a tree of held shapes (`Runtime/Core/FlightCycle.cs`),
each drifting slowly so that it is not a statue carried about:

- **Level**, over the velocity across the ground: hanging in place,
  upright, one knee a little lifted and both feet pointed; and ten ways of
  travelling, each the whole figure tipped about the middle of the trunk
  toward where it is going (36° ahead at VRChat's run and up to 52°
  beyond it, 16° back backing away, banked 20° sideways), the legs
  trailing behind the hips, the head holding back three quarters of the
  tip so the gaze stays ahead, arms swept back going ahead and held out
  backing away. Leftward travel is the rightward shapes mirrored.
- **Rising** and **sinking**, over `VelocityY`: beyond 2.5 m/s up, drawn
  out long with one knee ahead and the toes pointed; beyond 2.5 m/s down,
  knees bent, feet apart, arms out. Inside 0.4 m/s it is level, and
  between it blends.

The knees never come up far: the shapes were tried on an avatar in a long
skirt, whose lifted thigh came through the cloth at anything like a
superhero's knee.

A body whose head and hands are tracked takes 35 % of the tip in its hips
and legs and keeps its own chest, head and arms, as it does of the lean on
the ground. With hips and feet tracked the legs are the wearer's own
unless the avatar forces locomotion animations.

Every bake has it. The package's own walk (`LocomotionBake`) bakes these
shapes for the avatar's rig in its style. `CustomLocomotion` takes shapes
of the caller's own (`CustomMotions.FlightHover`, `Flying`, `FlightRising`,
`FlightSinking`; left null, flight plays what the ground does): the
wirenook bot flies as it slides, rigid and tipped, at every speed from
hanging in place. And for an avatar that otherwise moves as VRChat moves
it, `FlightLocomotion.Build` writes a Base controller that is VRChat's
default one, state for state and playing the default's own motions (the
very assets the SDK's default controller refers to, taken from it by state
name at build time, so an SDK that renames one fails loudly), with
`Flying` added and its shapes baked on that avatar's rig. The meta figure
of cass-avatar uses that.

Checked in the editor: `FlightCycle` has five headless tests (off the
ground with legs that reach, at every sample, moment and style; tips the
way it goes and further the faster; legs trail and the gaze stays ahead;
rising and sinking differ; a tracked body keeps its chest and arms). The
baked clips are sampled back onto the rig like every other clip, and the
controller check plays the state: on with the switch, kept through a jump
and a crouch, ended by sitting and taken back on standing, taken over
from a fall, ankles 8.5 cm up and the head 21.6 cm ahead at 4 m/s on the
default rig. The shapes were looked at on cass, the robot and the meta
figure from the side and the front quarter. Not run in the client: how it
sits with tracked head and hands, and how the 0.3 s fades in and out look
when the cloud appears.

Rebuild it with `Tools > Wirenook > Locomotion > Rebuild Flight`
(`Wirenook.Locomotion.Editor.FlightBuild.Rebuild`). The cloud model comes
from `blender/`.

Not yet run in the VRChat client. It rests on two things only a client can
confirm: that a collider on your own avatar holds up your own player
capsule (the basis of every collider-flight prefab), and that jumping off
such a collider works as it does off world geometry. The collider is on
the Default layer. The thresholds above are first guesses.

## Dash

`Prefabs/Wirenook Dash.prefab` adds bursts of speed, for staff who have to
cross a world quickly while running a scene. VRChat gives an avatar no way
to change how fast its wearer walks, so this uses the same trick as
flight: a solid collider on your own avatar pushes your own player
capsule. It costs no synced bits, one constraint and one physics collider,
and with flight beside it the avatar ranks Medium on PC. It is left out of
Android and iOS builds, where VRChat disables avatar colliders.

A **Dash** folder in the menu holds three controls, all off or at rest
whenever the avatar is put on:

| Control | What it does |
| --- | --- |
| Dash on jump | While on, a jump while moving dashes the way you are moving. The next dash needs the ground first. |
| Hold to dash | Dashes again and again while held: the way you are moving, or straight ahead from a standstill. Letting go stops at once. Works whether or not Dash on jump is on. |
| Dash speed | A dial for how fast a dash carries you, from 6 m/s to 24 m/s (VRChat runs at 4). Starts at 10.5 and is remembered. |

Crouching, sitting in a station, or switching Dash on jump off while not
holding the button ends a dash at once.

How it works: a dash is a tall, upright capsule collider (0.5 m radius)
that appears just behind you, held still in the world where and which way
you were when the dash began, and sweeps forward along the direction you
were moving for 0.4 s at the chosen speed. Your capsule is pushed out in
front of it. The speed comes from the animation clock, not the frame rate;
if you are already moving faster than the wall, it never touches you. The
direction is copied from `VelocityX` and `VelocityZ` by a parameter driver
when a dash starts and the wall's frame is frozen at the same moment (a
VRChat Parent Constraint's Freeze To World), so turning during a dash
cannot swing the wall into you from the side. To steer while holding the
button, push the stick the new way: each new dash starts along the way you
are actually moving.

Every dash ends by itself, so nothing can keep pushing you on its own: a
push counts as moving, which is why the only ways to start one are a jump
(you must land again before the next) or the held button. Only your own
copy of the avatar ever turns the collider on. On everyone else's client
it rests switched off, and your client has no other player's capsule to
push, so the dash cannot move anyone else. It can shove a loose pickup
that is in the wall's path.

Rebuild it with `Tools > Wirenook > Locomotion > Rebuild Dash`
(`Wirenook.Locomotion.Editor.DashBuild.Rebuild`). `Check Dash`
(`DashCheck.Run`) plays the animator frame by frame in the editor and
checks: someone else's copy is never solid; a running jump dashes once at
the dial's speed, straight, and not again until landing; falling off a
ledge and a standing jump do not dash; crouching and switching off end a
dash within two frames; sitting stops everything; holding keeps dashing
and letting go stops within two frames; the dial at its top gives 24 m/s.

**This rests on a bug.** VRChat has said that avatar colliders moving
their wearer is unintended and will be fixed eventually, with flight and
other locomotion offered to world authors in its place
([Build 772: fix flying colliders](https://feedback.vrchat.com/bug-reports/p/build-772-fix-flying-colliders)).
When it is fixed the dash will simply stop doing anything; nothing else
breaks. It is the same mechanism the widely used jump-dash prefabs rely
on (KirianVR's free Dash System, after DangerKitty and Shr00m; GoGo Fly's
dash), which dash the way you are moving when you jump.

Not yet run in the VRChat client. To check there, with a friend watching:

1. Switch Dash on jump on, run and jump: you are carried a few metres
   further than a jump alone, straight ahead. Standing still and jumping,
   nothing happens. Walking off a ledge, nothing happens.
2. Turn the dial to each end and dash: slow is about half again a jump's
   reach, fast about four times.
3. Hold "Hold to dash" standing still: you go straight ahead and stop the
   moment you let go. Hold it while strafing: you go sideways.
4. Crouch in the middle of a dash: it stops. Sit in a chair and press the
   button: nothing.
5. Dash into a wall at the fastest setting: you stop at the wall and do not
   pass through it. (If you do pass through, lower `FastestSpeed`.)
6. Ask the friend: they see you move quickly and are not pushed when you
   dash into them or past them. A pickup in your path may be knocked over.
7. Desktop and VR both, and once at a low frame rate (a busy instance):
   the speed should feel the same.
8. With Flight on, jump while moving: you dash and still land on the
   cloud.

## Stepladder and nap: what was checked

Rebuild them with `Tools > Wirenook > Locomotion > Rebuild Stepladder` and
`Rebuild Nap`.

`Tools > Wirenook > Locomotion > Check Stepladder` plays the ladder's
animator as the wearer's client and as a viewer's, with the contacts'
readings given and the parameter drivers carried out: the sums (an ankle
12 cm above the other reads 0.120 m; thighs hanging -0.300, level 0.300),
the platform at the lower ankle for both and unmoved by feet within 3 cm
of level, under the hips for both when sitting with trackers on and not
without them, not for one knee and not for a sixth of a second, and a
copy on someone else's client deciding nothing. On built avatars (`cass-adv`
and the robot) the thigh points were measured 15 cm down and 15 cm
forward of the hip joints in the avatar's own axes, and the seat 10 cm
straight below the hip bone, whatever way the rig's bones are turned.

The ladder has been worn in the client (it comes out, and follows the
feet); the lower foot and the sitting have not. The nap has not been run
in the client. Checked in the editor: both
build onto an avatar through Modular Avatar and Avatar Optimizer with every
curve arriving at an object that exists; the nap lands in the Action layer
after VRChat's default layers with its weight control pointing at its own
pose layer; the nap pose was looked at on an avatar from three cameras at
four moments of its loop; `NapCycle` has three headless tests.

Not checked, because only a client can:

- That the six contacts of the ankles and thighs read heights as the one
  under the platform did (it was the only one worn in the client, and is
  gone: the ladder now comes out by the ankles' two), that the sums made
  of them come out as in the editor, and how the 0.15 s and 0.3 s moves
  look with a viewer's copy of the feet a little behind the wearer's.
- Where sitting begins in practice. Halfway between hanging and level is
  a first guess; `SitAbove` and `StandBelow` in `StepladderBuild` move it.

- That the ground contact's reading is the soles' height in metres. If it
  is scaled otherwise the ladder comes out at the wrong height or not at
  all; the two thresholds in `StepladderBuild` are the place to correct it.
- That an avatar's root stays on the ground while the play space is moved,
  which is what the whole idea rests on, and how `Grounded` behaves then.
- The constraints. Two weighted sources should put a step at their
  weighted average; `net.wirenook.world-sync` relies on the same thing and
  has not seen it in a client either.
- How the nap sits over VRChat's own AFK pose in the legs and feet, which
  come from both, and whether 0.25 s is long enough to fade out under
  VRChat's own blend back to tracking.
- The nap on the menu's switch alone, with the wearer still tracked: that
  taking the body from tracking every two seconds holds it, and that
  nothing shows at each taking.

## Development

Requires Unity 2022.3.22f1 (see `ProjectSettings/ProjectVersion.txt`) via a VPM
client (prefer [ALCOM](https://vrc-get.anatawa12.com/en/alcom/)).
Requires [.NET SDK](https://dotnet.microsoft.com/download) 11 for headless checks.

Open: add this folder as a project in your VPM client, then open in Unity. The
client installs the defaults pinned in `Packages/vpm-manifest.json`: the
VRChat Avatars SDK, [lilToon](https://lilxyzw.github.io/lilToon/), and
[Modular Avatar](https://modular-avatar.nadena.dev/) (with NDMF). Add their
listings to your client once: `https://lilxyzw.github.io/vpm-repos/vpm.json`
and `https://vpm.nadena.dev/vpm.json`

Test (editor): Window > General > Test Runner, EditMode tab

```bash
scripts/check-meta.sh          # every visible file has a committed .meta
scripts/check-manifests.py     # package.json sanity across Packages/
scripts/format.sh --check      # dotnet-format over the CI-visible C#
scripts/test.sh                # headless NUnit run of Runtime/Core + Tests
scripts/build-packages.sh      # VPM .zip + .unitypackage per package -> dist/
```

Everything in `Runtime/Core/` is engine-free C# (`System.Numerics` for
vectors) and is what `scripts/test.sh` compiles; the `GaitProfileAsset`
wrapper, the baker and the controller generator are Unity code and are
exercised by `LocomotionBuild.Verify()` instead.

### Advanced

Pre-commit hook and git filters: `scripts/setup-git.sh` (runs the meta and
manifest checks)

Release:

1. Bump `version` in the package's `package.json`
2. Commit and push
3. Push a tag named for that version (`v` and the number) — CI makes the GitHub release and attaches the `.zip`
   and `.unitypackage` for every package whose version matches the tag
4. Add the repository to your listing's `githubRepos`
   ([CassidyPrather/vpm](https://github.com/CassidyPrather/vpm)) once; every
   later release is picked up from the release assets automatically

See [docs/GETTING_STARTED.md](docs/GETTING_STARTED.md) for curated links:
tooling, docs, avatar frameworks, asset sources, and so on and so forth.

## Legal

Copyright 2026 Cassidy Prather <cassidy@wirenook.net>

Everything in this repository henceforth is licensed under
[AGPLv3](https://www.gnu.org/licenses/agpl-3.0.html) (See `LICENSE`) unless
otherwise specified.

As a special exception, the copyright holders give permission to link this
Program with the VRChat SDK and with Unity Technologies' proprietary engine
components, and to convey the resulting work under terms of your choice,
provided that you also convey the Corresponding Source of this Program under
the terms of the GNU Affero General Public License version 3 in all other
respects. (This exception also in `LICENSE_ADDENDUM`.)

## Credits

Descended from https://github.com/vrchat-community/template-package
([VRCHAT DISTRO LICENSE FILE](https://github.com/vrchat-community/template-package/blob/d9cf13fe9f56867cbf7315a4dbbf1901bc1537ec/Packages/com.vrchat.core.bootstrap/License.md))

The shipped bake was made by posing the robot avatar from the VRChat Avatars
SDK's samples; the generated clips hold only humanoid muscle values, and
nothing from that model is redistributed here. The generated controllers
reference the SDK's `proxy_low_crawl_*` clips, for lying prone, and its
`VRCAnimatorTrackingControl` behaviour, which every project with the SDK
already has.

Vendored third-party material is inventoried in [CREDITS.md](CREDITS.md).
