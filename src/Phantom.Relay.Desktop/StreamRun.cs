// Copyright (c) 2026 Phantom.Relay. All rights reserved.

using Phantom.Engine.Content.Storage;
using Phantom.Relay.App.Pictures;
using Phantom.Relay.App.Setup;
using Phantom.Relay.Profiles;
using Phantom.Relay.Stream.Feedback;
using Phantom.Relay.Stream.Setup;
using Phantom.Relay.Xbox.Session;

namespace Phantom.Relay.Desktop;

/// <summary>
/// One run of the desktop as its switches and the user's store set it up: the service, the profiles and the stream's
/// settings, the setup and where its lines show (the window's screen and the text console), the window's start, whether
/// it presents only new pictures, the external frame generator where Nightcast's own cannot run (lsfg-vk on Linux),
/// and the user's store (the gateway's pairing token is kept there).
/// </summary>
internal sealed record StreamRun(
    IXHomeSessionService Sessions,
    IReadOnlyList<StreamProfile> Profiles,
    StreamSettings Settings,
    BitrateFeedback Feedback,
    bool Fullscreen,
    bool NewPicturesOnly,
    ISetupFlow Setup,
    ScreenWriter Screen,
    ScreenConsoleChoice Choice,
    TimeProvider Clock,
    IExternalFrameGeneration? External,
    IPersistentStore Store);
