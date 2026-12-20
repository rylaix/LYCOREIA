// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
#if LYCOREIA_TEST
using Lycoreia.Game.Avatars;
using Lycoreia.Players;
using Lycoreia.Net.Messages;
using Lycoreia.Owned.Shared.Managers;

namespace Lycoreia.Owned.Shared.Utils;

/// <summary>
/// Drives a remote avatar from the LYCOREIA_TEST_AVATAR control file.
/// The rig supplies movement, look and action inputs to the remote animation pipeline.
/// A debug camera follows the selected body part and saves captures under the mod data directory.
/// Control file lines, one per line (a rewrite replays the action lines):
/// view (front, side, back, left, threequarter, top, fp, local*), dist, yaw, focus (body, lefthand, righthand, nozzle), focusY;
/// pitch (degrees, + = down), aim, strafe, moving, air, jet, vac (remote cone on/off), speed (motion time scale);
/// shot, empty, switch, pulse, kick; case (turn, look, sweep, flick, quarter, grid, stop, vacshot, shots, empties,
/// switches, heldfire, kick, turnkick, flick90, flick180, spin360, spin720, pitchfast, pitchstep), packets=20, trace;
/// capture=name (screenshot), tune.Name=value (fields of AvatarPose, HoldPose, MotionPose, ActionPose, KickPose).
/// Also writes UserData/Lycoreia/test-animclips.txt (all loaded AnimationClips) once.
/// </summary>
internal static class TestAvatarRig
{
    private const string AvatarId = "TEST_AVATAR";
    private static readonly string? ControlPath = Environment.GetEnvironmentVariable("LYCOREIA_TEST_AVATAR");
    internal static bool Enabled => !string.IsNullOrEmpty(ControlPath);

    private static RemoteAvatar? avatar;
    private static int airborne;
    private static Camera? debugCamera;
    private static Vector3 anchor;
    private static float anchorYaw;
    private static float nextReadAt;
    private static DateTime lastWrite;
    private static bool clipsDumped;

    private static CameraSweep sweep;
    private static bool packets;
    private static string scenario = "turn";
    private static int firstStep, fired;
    private static bool trace;
    private static string? capture;
    private static float captureAt;
    private static float pitch, aim, strafe, turnTime = -1;
    private static bool jet;
    private static string view = "front";
    private static float distance = 2.6f;
    private static bool moving;
    private static bool vacOn;
    private static float baseYaw;
    private static uint vacPoseSequence;
    private static float focusHeight = 1.05f;
    private static float orbitOverride = float.NaN;
    private static string focusBone = string.Empty;

    internal static void Pump()
    {
        if (string.IsNullOrEmpty(ControlPath))
            return;

        try
        {
            var scene = SceneContext.Instance;
            if (!scene || !scene.player || !Lycoreia.Game.GameState.Ready || PlayerPrefab == null)
                return;

            if (avatar == null)
                Spawn(scene);
            ReadControl();
            Drive();
            if (!clipsDumped)
                DumpClips();
        }
        catch (Exception ex)
        {
            OwnedLog.LogWarning($"[test-avatar] {ex}");
        }
    }

    private static void Spawn(SceneContext scene)
    {
        var player = scene.player.transform;
        var flatForward = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
        anchor = player.position + flatForward * 4f;
        anchorYaw = Quaternion.LookRotation(flatForward).eulerAngles.y;

        avatar = RemoteAvatars.Current?.Ensure(AvatarId, "Test Avatar");   // the normal remote-avatar path
        if (avatar == null)
            return;

        var cameraObject = new GameObject("LycoreiaTestCamera");
        debugCamera = cameraObject.AddComponent<Camera>();
        debugCamera.depth = 90f;
        debugCamera.nearClipPlane = 0.05f;
        debugCamera.fieldOfView = 50f;
        OwnedLog.LogMessage($"[test-avatar] spawned at {anchor} yaw={anchorYaw:F0}");
    }

    private static void ReadControl()
    {
        var now = UnityEngine.Time.unscaledTime;
        if (now < nextReadAt || !File.Exists(ControlPath))
            return;
        nextReadAt = now + 0.25f;

        var write = File.GetLastWriteTimeUtc(ControlPath!);
        if (write == lastWrite)
            return;
        lastWrite = write;

        foreach (var line in File.ReadAllLines(ControlPath!))
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2)
                continue;
            var value = parts[1].Trim();
            switch (parts[0].Trim())
            {
                case "pitch": float.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out pitch); break;
                case "view": view = value; break;
                case "dist": float.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out distance); break;
                case "moving": moving = value == "1"; break;
                case "here" when avatar && value == "1":
                    var scene = SceneContext.Instance;
                    var flat = Vector3.ProjectOnPlane(scene.player.transform.forward, Vector3.up).normalized;
                    anchor = scene.player.transform.position + flat * 4f;
                    anchorYaw = Quaternion.LookRotation(flat).eulerAngles.y;
                    baseYaw = anchorYaw;
                    OwnedLog.LogMessage($"[test-avatar] moved to {anchor} yaw={anchorYaw:F0}");
                    break;
                case "away" when avatar && value == "1":
                {
                    // Park the test avatar 30 m ahead (keeps it out of first-person kick tests).
                    var player = SceneContext.Instance.player;
                    var ahead = Vector3.ProjectOnPlane(player.transform.forward, Vector3.up).normalized;
                    anchor = player.transform.position + ahead * 30f;
                    OwnedLog.LogMessage($"[test-avatar] parked at {anchor}");
                    break;
                }
                case "face" when avatar:
                    if (float.TryParse(value, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var face))
                        anchorYaw = baseYaw + face;
                    break;
                case "foliage":
                    float.TryParse(value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out Lycoreia.Owned.Components.FX.RemoteVacuumFoliage.TestStrengthScale);
                    break;
                case "capture":
                    if (value.Length is > 0 and < 65 && value.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                    {
                        capture = Path.Combine(ModPaths.DataDirectory, "shots", value + ".png");
                        captureAt = UnityEngine.Time.unscaledTime + .5f;
                    }
                    break;
                case "packets": packets = value == "20"; break;
                case "trace": trace = value == "1"; break;
                case "turn":
                case "case":
                    scenario = parts[0].Trim() == "turn" ? "turn" : value;
                    sweep = default;
                    packets = false;
                    turnTime = 0;
                    firstStep = AvatarLookRig.steps;
                    fired = 0;
                    moving = jet = false;
                    if (vacOn) SetVac(false);
                    pitch = strafe = 0;
                    airborne = 0;
                    break;
                case "aim": aim = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); turnTime = -1; break;
                case "strafe": strafe = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                case "speed": avatar!.MotionSpeed = Mathf.Clamp(float.Parse(value, System.Globalization.CultureInfo.InvariantCulture), .02f, 2); break;
                case "jet": jet = value == "1"; break;
                case "empty": avatar!.Actions.Trigger(PlayerFxKind.ShootEmpty); break;
                case "shot": avatar!.Actions.Trigger(PlayerFxKind.Shoot); break;
                case "switch": avatar!.Actions.Trigger(PlayerFxKind.SlotChange); break;
                case "pulse": avatar!.Actions.Trigger(PlayerFxKind.Shockwave); break;
                case "vac":
                    SetVac(value == "1");
                    break;
                case "focus": focusBone = value == "body" ? string.Empty : value; break;
                case "focusY": float.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out focusHeight); break;
                case "yaw": orbitOverride = value == "off" ? float.NaN :
                    float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                case "warmup": float.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out RemoteAvatar.TestWarmup); break;
                case "kick" when avatar != null && value != "0":
                    avatar!.PlayKick(); // any new value replays (e.g. kick=1, kick=2, ...)
                    break;
                case "air": int.TryParse(value, out airborne); break;
                case "fplook" when SceneContext.Instance && SceneContext.Instance.Player:
                {
                    // First-person look pitch in degrees down (0 = level, 85 = at the feet), keeping the yaw.
                    var player = SceneContext.Instance.Player;
                    var down = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture) * Mathf.Deg2Rad;
                    var lookFlat = Vector3.ProjectOnPlane(Camera.main ? Camera.main.transform.forward : player.transform.forward, Vector3.up).normalized;
                    var eye = Camera.main ? Camera.main.transform.position : player.transform.position + Vector3.up * 1.8f;
                    AimCameraAt(player, eye + lookFlat * Mathf.Cos(down) * 5f - Vector3.up * Mathf.Sin(down) * 5f);
                    break;
                }
                case "ping" when value != "0":
                    PlayerPings.TryPing(); // local ping where the camera looks; any new value repeats
                    break;
                case "avping" when value != "0" && SceneContext.Instance && SceneContext.Instance.Player:
                {
                    // The test avatar pings the ground <value> m ahead of the local player (a "friend's" ping).
                    var player = SceneContext.Instance.Player.transform;
                    var ahead = float.TryParse(value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var metres) ? metres : 8f;
                    // Aim from chest height at the ground <ahead> m in front (stays under roofs).
                    var pingEye = Camera.main ? Camera.main.transform : player;
                    var pingFlat = Vector3.ProjectOnPlane(pingEye.forward, Vector3.up).normalized;
                    var from = pingEye.position;
                    var aim = (player.position + pingFlat * ahead - from).normalized;
                    if (Physics.Raycast(from, aim, out var hit, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        PlayerPings.Show(AvatarId, hit.point, hit.normal,
                            Lycoreia.Game.SceneGroups.IdOf(SystemContext.Instance.SceneLoader._currentSceneGroup));
                    break;
                }
                case "fpkick" when value != "0":
                    FirstPersonLegs.Play(); // any new value replays
                    break;
                case "kickspeed": KickRig.TestKickSpeed =
                    float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                case "look": RemoteAvatar.TestLookAround = value == "off" ? float.NaN :
                    float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); break;
                default:
                    if (parts[0].StartsWith("tune.", StringComparison.Ordinal) &&
                        float.TryParse(value, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var number))
                    {
                        var field = typeof(AvatarPose).GetField(parts[0][5..].Trim()) ??
                                    typeof(HoldPose).GetField(parts[0][5..].Trim()) ??
                                    typeof(MotionPose).GetField(parts[0][5..].Trim()) ??
                                    typeof(ActionPose).GetField(parts[0][5..].Trim()) ??
                                    typeof(KickPose).GetField(parts[0][5..].Trim());
                        if (field != null)
                            field.SetValue(null, number);
                        else
                            OwnedLog.LogWarning($"[test-avatar] unknown tuning {parts[0]}");
                    }
                    break;
            }
        }

        OwnedLog.LogMessage($"[test-avatar] pose pitch={pitch} view={view} dist={distance} moving={moving}");
    }

    private static void SetVac(bool active)
    {
        vacOn = active;
        Lycoreia.Owned.Components.FX.RemoteVacuumSuctionFX.SetSuction(AvatarId, active, out var result);
        OwnedLog.LogMessage($"[test-avatar] vac={active} {result}");
    }

    private static void Drive()
    {
        if (avatar == null)
            return;

        bool send = true;
        if (turnTime >= 0)
        {
            float t = turnTime;
            if (scenario == "stop") moving = t < 1.5f;
            if (scenario == "grid") pitch = (Math.Min(8, (int)t) / 3 - 1) * 60;
            aim = scenario switch
            {
                "grid" => (Math.Min(8, (int)t) % 3 - 1) * 60,
                "quarter" => t < .5f ? 0 : 90,
                "turn" => t < .5f ? 0 : t < 1 ? 25 : t < 2.5f ? 110 : 0,
                "look" => t < .5f || t >= 3 ? 0 : 25,
                "sweep" => 110 * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - .25f) / 5)),
                "flick" => t < .6f ? 0 : t < 1.8f ? -80 : t < 3 ? 80 : 0,
                "turnkick" => t < .5f ? 0 : 95,
                _ => 0
            };
            if (scenario is "flick90" or "flick180" or "spin360" or "spin720" or "pitchfast" or "pitchstep")
            {
                send = sweep.Sample(scenario, t, packets, out var sampleYaw, out var samplePitch);
                if (send) { aim = sampleYaw; pitch = samplePitch; }
            }
            if (scenario == "vacshot")
            {
                bool active = t >= .5f && t < 2 || t >= 3.5f && t < 5;
                if (active != vacOn) SetVac(active);
                if (t >= 5 && fired == 0)
                {
                    avatar.Actions.Trigger(PlayerFxKind.Shoot);
                    fired++;
                }
            }
            if (scenario is "shots" or "switches" or "empties" or "heldfire")
            {
                var kind = scenario switch
                {
                    "shots" or "heldfire" => PlayerFxKind.Shoot,
                    "empties" => PlayerFxKind.ShootEmpty,
                    _ => PlayerFxKind.SlotChange
                };
                float interval = scenario == "heldfire" ? .24f : kind == PlayerFxKind.SlotChange ? .32f : .19f;
                if (fired < (scenario == "heldfire" ? 16 : 8) && t >= .5f + fired * interval)
                {
                    avatar.Actions.Trigger(kind);
                    fired++;
                }
            }
            if (scenario is "kick" or "turnkick" && fired == 0 && t >= (scenario == "kick" ? .75f : 1.7f))
            {
                avatar.PlayKick();
                fired++;
            }
            turnTime += UnityEngine.Time.unscaledDeltaTime * avatar.MotionSpeed;
        }
        if (trace || turnTime >= 0 && turnTime <= (scenario == "grid" ? 9f : 6.5f))
        {
            var t = AvatarLookRig.trace;
            var v = VacHold.trace;
            var h = VacHold.detail;
            var stance = AvatarLookRig.stanceTrace;
            var hold = avatar.Hold;
            var cone = avatar.Suction;
            OwnedLog.LogMessage($"[turn] case={scenario} t={turnTime:F3} steps={AvatarLookRig.steps - firstStep} hips={t.hips:F2} aim={t.aim:F2} angles={t.spine:F2},{t.chest:F2},{t.neck:F2},{t.head:F2} L={t.left.ToString("F4")} R={t.right.ToString("F4")} error={t.leftError:F4},{t.rightError:F4} " +
                $"palmL={v.left.X:F4},{v.left.Y:F4},{v.left.Z:F4} palmR={v.right.X:F4},{v.right.Y:F4},{v.right.Z:F4} grip={v.le:F5},{v.re:F5} barrel={v.lb:F4},{v.rb:F4} torso={v.lt:F4},{v.rt:F4} tank={v.lk:F4},{v.rk:F4} upper={h.upper:F4} vac={h.vac:F4} palmGap={h.palm:F4} bar={h.support:F3} measured={h.measured} front={h.front:F3} rear={h.rear:F3} " +
                $"lookHips={AvatarLookRig.twist:F3} correction={hold?.Correction:F3} elbowChanges={hold?.SideChanges} armGap={hold?.ArmGap:F5} cuffGap={hold?.CuffGap:F5} " +
                $"kickM={hold?.KickDistance:F5} liftM={hold?.KickLift:F5} sideM={hold?.KickSide:F5} joltDeg={hold?.Jolt:F3} tubeDeg={hold?.Mechanism.BarrelAngle:F2} tubeDps={hold?.Mechanism.TubeSpeed:F2} coilDps={hold?.Mechanism.CoilSpeed:F2} flapDeg={hold?.Mechanism.FlapAngle:F2} radial={hold?.Mechanism.Width:F5} axial={hold?.Mechanism.Length:F5} mouthDrift={hold?.Mechanism.MouthDrift:F6} " +
                $"pumpT={hold?.Mechanism.SwitchTime:F4} pumpZ={hold?.Mechanism.Travel:F5} pumpY={hold?.Mechanism.Lift:F5} pumpM={hold?.Mechanism.Metres:F5} shotT={hold?.Mechanism.ShotTime:F4} coilDeg={hold?.Mechanism.Angle:F2} spiral={hold?.Mechanism.Color:F4} " +
                $"handleM={hold?.AxisDistance:F5} fingerDeg={hold?.FingerAngle:F2} palmDeg={hold?.PalmAngle:F2} curlDeg={hold?.CurlAngle:F2} lookDeg={hold?.AimError:F3} upDot={hold?.UpDot:F3} nozzleM={cone?.NozzleGap ?? -1:F5} coneDeg={cone?.AxisError ?? -1:F3} stance={stance.left:F3},{stance.right:F3} plant={stance.blend:F3} twist={stance.twist:F1}");
        }
        if (vacOn) avatar.Actions.RefreshSuction();
        else avatar.Actions.Trigger(PlayerFxKind.RunEnd);
        if (jet) avatar.Actions.Jet();
        if (send) avatar.Push(new Lycoreia.Net.Messages.PlayerUpdate
        {
            PlayerId = AvatarId, Position = anchor.ToWire(), BodyYaw = anchorYaw, LookYaw = anchorYaw + aim, LookPitch = pitch, MoveX = strafe,
            SceneGroup = Lycoreia.Game.SceneGroups.IdOf(SystemContext.Instance.SceneLoader._currentSceneGroup),
            Moving = moving, Sprinting = moving && scenario == "stop" && turnTime >= 0, Airborne = airborne, SpeedZ = moving ? 6f : 0f, MoveZ = moving ? 1f : 0f
        }, UnityEngine.Time.unscaledTimeAsDouble);

        if (vacOn && send)
        {
            // Stand-in for the network pose: body-relative nozzle aimed along the look pitch.
            Lycoreia.Owned.Components.FX.RemoteVacuumSuctionFX.ApplySuctionPose(AvatarId, unchecked(++vacPoseSequence),
                new Vector3(0.25f, 1.1f, 0.6f), Quaternion.Euler(90f + pitch, aim, 0f), false); // aim = local up
        }

        if (!debugCamera)
            return;
        // view=fp: back to the player's own first-person camera (to see the local first-person kick legs).
        debugCamera!.enabled = view != "fp";
        if (view == "fp")
            return;
        // Same layers as the player camera (hides the environment-interaction-only particles).
        if (Camera.main && Camera.main != debugCamera)
            debugCamera.cullingMask = Camera.main.cullingMask;

        var avatarRotation = Quaternion.Euler(0f, anchorYaw, 0f);
        // view=local*: orbit the local player instead of the test avatar (local, localside, localback, localleft).
        var localView = view.StartsWith("local", StringComparison.Ordinal) && SceneContext.Instance && SceneContext.Instance.player;
        if (localView)
            avatarRotation = Quaternion.Euler(0f, SceneContext.Instance.player.transform.eulerAngles.y, 0f);
        var orbitYaw = view switch
        {
            "side" or "localside" => 90f,
            "back" or "localback" => 180f,
            "left" or "localleft" => -90f,
            "threequarter" => 40f,
            _ => 0f
        };
        if (!float.IsNaN(orbitOverride))
            orbitYaw = orbitOverride;
        var lift = view == "top" ? 1.5f : 0.2f;
        var offset = Quaternion.Euler(0f, orbitYaw, 0f) * new Vector3(0f, 0f, distance);
        var focus = (localView ? SceneContext.Instance.player.transform.position : avatar!.transform.position) +
                    Vector3.up * focusHeight;
        if (focusBone == "nozzle" && avatar.Hold is { Ready: true } holdRig)
            focus = holdRig.Nozzle;
        if (focusBone == "lefthand" || focusBone == "righthand")
        {
            var bone = avatar.animator?.GetBoneTransform(
                focusBone == "lefthand" ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (bone)
                focus = bone!.position;
        }
        debugCamera!.transform.position = focus + avatarRotation * offset + Vector3.up * lift;
        debugCamera.transform.LookAt(focus);
        if (capture != null && UnityEngine.Time.unscaledTime >= captureAt)
        {
            var path = capture;
            capture = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ScreenCapture.CaptureScreenshot(path, 1);
        }
    }

    private static void DumpClips()
    {
        clipsDumped = true;
        var clips = Resources.FindObjectsOfTypeAll<AnimationClip>();
        var lines = clips.Where(c => c)
            .Select(c => $"{c.name}\thuman={c.humanMotion}\tlen={c.length:F2}")
            .Distinct()
            .OrderBy(l => l, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        File.WriteAllLines(Path.Combine(ModPaths.DataDirectory, "test-animclips.txt"), lines);
        OwnedLog.LogMessage($"[test-avatar] dumped {lines.Length} animation clips");
    }

    // Stand-in (the gameplay bot that owned AimCameraAt is not included): turns the player to the target's yaw and
    // the camera to its pitch.
    private static void AimCameraAt(GameObject player, Vector3 target)
    {
        var cam = Camera.main; if (!player || !cam) return;
        var dir = target - cam.transform.position; if (dir.sqrMagnitude < 1e-6f) return;
        var look = Quaternion.LookRotation(dir.normalized);
        player.transform.rotation = Quaternion.Euler(0f, look.eulerAngles.y, 0f);
        cam.transform.rotation = look;
    }
}
#endif
