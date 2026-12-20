// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
namespace Lycoreia.Game.Avatars;

public sealed partial class RemoteAvatar
{
    partial void OwnedSetup()
    {
        if (!hasAnimationController) return;
        SetupFingers();
    }

    partial void OwnedTick(float dt)
    {
        if (!hasAnimationController) return;
        AnimateKick();
        var warmup = UpdateIdleTimers();
        var release = WarmupRelease(warmup);
        var curl = LeftFingerCurl(warmup, release);
        ApplyLeftFingers(curl);
    }

    partial void OwnedDestroy() { kickRig = null; }
}
