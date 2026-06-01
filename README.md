# Dapr Actors Demo

A small but complete app that shows off the Dapr [Actors building block](https://docs.dapr.io/developing-applications/building-blocks/actors/actors-overview/).

The premise: a building full of smoke detectors. Each detector is a tiny, independent, **stateful** object — a Dapr *actor*. A single manager actor keeps track of them all. When one detector senses smoke, the manager cascades the alarm to every detector, and a Dapr *reminder* clears them again a few seconds later.

There's a web UI on top so you can add detectors, set them off, and watch their state update live.

> You get to write plain C# objects and let Dapr handle where they live, how their state is persisted, how they're addressed, and how timers fire.

---

## What an actor gives you

A Dapr actor is just a class. You don't `new` it up and you don't decide where it runs — you address it by **type + id** and the Dapr runtime activates one for you on demand, routes your call to it, and persists whatever state it stashes.

This app has two actor types:

| Actor | Id | Role |
|-------|-----|------|
| `SmokeDetectorActor` | one per device (`"1"`, `"2"`, …) | Holds a single detector's location and status (`ready` / `alarm`). |
| `DeviceManagerActor` | a single well-known id | Tracks every registered detector and orchestrates alarms across all of them. |

A few things you get "for free" once something is an actor:

- **Identity & addressing** — `CreateActorProxy<ISmokeDetectorActor>(id, "smoke-detector")` hands you a proxy that looks like a local object but calls the real actor wherever it lives. If no actor with that id exists yet, calling it creates one.
- **State** — `StateManager.GetStateAsync` / `SetStateAsync` reads and writes the actor's own slice of state, persisted to a state store (Valkey/Redis here).
- **Single-threaded by default** — Dapr won't run two method calls on the same actor instance at once, so you don't write locks. (This app turns on *reentrancy* so an actor can call back into the chain without deadlocking.)
- **Reminders** — durable, persisted timers. `RegisterReminderAsync` schedules a callback that survives restarts; the actor implements `IRemindable` to receive it.
- **Dependency injection** — actors are constructed through the normal ASP.NET Core container, so they can take services in their constructor (this app injects a SignalR hub).

---

## How it fits together

```mermaid
flowchart LR
    UI["Web UI<br/>(React + SignalR)"]

    subgraph service["Service (ASP.NET Core)"]
        REST["REST endpoints<br/>add / trigger / clear"]
        HUB["SignalR hub<br/>live state push"]
    end

    subgraph dapr["Dapr sidecar"]
        MGR["DeviceManagerActor<br/>(singleton)"]
        D1["SmokeDetectorActor 1"]
        D2["SmokeDetectorActor 2"]
        REM(["reminder:<br/>clear alarms"])
    end

    STATE[("State store<br/>Valkey / Redis")]

    UI -- "commands (HTTP)" --> REST
    REST -- "actor calls" --> MGR
    MGR -- "fan out" --> D1 & D2
    D1 -- "smoke detected" --> MGR
    MGR -. "schedules" .-> REM
    REM -. "fires, clears all" .-> MGR
    D1 & D2 -- "state changed" --> HUB
    HUB -- "push update" --> UI
    D1 & D2 -. "persist" .-> STATE
    MGR -. "persist" .-> STATE
```

The interesting cascade is the loop in the middle:

1. The UI tells one detector "you sense smoke" (a REST call → `SmokeDetected`).
2. That detector calls the **manager** — an actor calling another actor.
3. The manager fans the alarm back out to **every** detector (`SoundAlarm`), and schedules a **reminder** to clear them after a few seconds.
4. Each detector, as its state changes, pushes an update out over **SignalR** so the UI lights up in real time.
5. When the reminder fires, the manager clears every detector and the UI settles back to `ready`.

Everything around the actors — the cache, the service, the UI container, and a reverse proxy to tie them together on one hostname — is wired up by **.NET Aspire** in `AppHost/AppHost.cs`, so a single command starts the whole thing.

---

## Prerequisites

- [Dapr CLI, initialized](https://docs.dapr.io/getting-started/) (`dapr init`)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Podman or Docker

## Run it

From this `actors/csharp/sdk` directory, start the Aspire app host:

```bash
dotnet run --project AppHost
```

That brings up everything: the state store, the Dapr-sidecar'd service, the UI, and the proxy. Watch the console for the **Aspire dashboard** URL to see each resource and its logs.

Once it's up, open the UI:

```
http://dapr-actors.localhost
```

Add a detector or two, hit **Trigger**, and watch every detector flip to `alarm` and then clear itself a few seconds later. The service's API is also browsable (OpenAPI / Scalar) — find its endpoint in the Aspire dashboard.

---

## Where to look in the code

| File | What's interesting |
|------|--------------------|
| `Service/SmokeDetectorActor.cs` | A stateful actor: persists its own data, calls another actor, and pushes live updates via an injected SignalR hub. |
| `Service/DeviceManagerActor.cs` | A singleton actor that orchestrates the others and uses a **reminder** (`IRemindable`) to auto-clear alarms. |
| `Service/Program.cs` | Registers actor types, turns on reentrancy, and wires up the actor handlers, hub, and endpoints. |
| `Service/DeviceManagerEndpointExtensions.cs` | The thin REST layer that turns HTTP requests into actor calls via `IActorProxyFactory`. |
| `AppHost/AppHost.cs` | The Aspire composition — state store, service + Dapr sidecar, UI, and proxy in one place. |
| `ui/src/smartDevice.ts` | The browser client: REST for commands, one SignalR hub for live state. |

Want to go deeper on actors? See the [Actors overview](https://docs.dapr.io/developing-applications/building-blocks/actors/actors-overview/) and the [.NET Actors SDK docs](https://docs.dapr.io/developing-applications/sdks/dotnet/dotnet-actors/).
