# Architecture Overview

Hexegg is a personal AI agent platform built around a .NET 10 host, a channel layer, a reasoning layer, a memory layer, runtime skills, scheduled work, and containerized sidecars for model routing, vector search, document parsing, and messaging.

## Solution Components

| Project | Responsibility |
|---------|----------------|
| `Hexegg.Core` | Shared configuration, interfaces, enums, and message/context/wiki models. |
| `Hexegg.Commander` | Inbound channel routing, message normalization, and Signal adapters. |
| `Hexegg.Thinker` | Prompt assembly, Microsoft Agent Framework integration, tool adaptation, model routing, and worker-agent orchestration. |
| `Hexegg.Archivist` | Conversation sessions, 5W1H wiki memory, context gating, embedding cache, and Qdrant-backed knowledge search. |
| `Hexegg.Scheduler` | Cron scheduler and proactive jobs such as wiki maintenance and model limit synchronization. |
| `Hexegg.Plugins` | Built-in tools and runtime skill loading. |
| `Hexegg.Generators` | Source generation for tool registry support. |
| `Hexegg.Host` | ASP.NET Core API, Blazor UI, authentication, onboarding, message queue, channel delivery, health checks, and background services. |
| `Hexegg.Tests.Unit` | Unit tests for core behavior, host services/controllers, plugins, scheduler, thinker, commander, and archivist. |
| `Hexegg.Tests.Integration` | Integration tests for skill loading and basic cross-project behavior. |

## Component Dependency Diagram

```mermaid
graph TD
    Core[Hexegg.Core]
    Commander[Hexegg.Commander]
    Thinker[Hexegg.Thinker]
    Archivist[Hexegg.Archivist]
    Scheduler[Hexegg.Scheduler]
    Plugins[Hexegg.Plugins]
    Generators[Hexegg.Generators]
    Host[Hexegg.Host]

    Host --> Core
    Host --> Commander
    Host --> Thinker
    Host --> Archivist
    Host --> Scheduler
    Host --> Plugins
    Commander --> Core
    Thinker --> Core
    Thinker --> Archivist
    Thinker --> Plugins
    Archivist --> Core
    Scheduler --> Core
    Plugins --> Core
    Host -.->|source gen| Generators
```

## Runtime Topology

The default deployment is Docker Compose:

| Service | Role |
|---------|------|
| `hexegg-engine` | The ASP.NET Core host containing the web UI, APIs, Commander, Thinker, Archivist, Scheduler, and Plugins. |
| `hexegg-litellm` | LiteLLM proxy for model aliases, provider keys, and model routing indirection. |
| `hexegg-qdrant` | Vector store for wiki and document embeddings. |
| `hexegg-unstructured` | Document parser used by attachment and indexing flows. |
| `hexegg-indexer` | Python sidecar that scans wiki/documents, chunks content, generates embeddings through LiteLLM, and writes vectors to Qdrant. |
| `hexegg-signal` | HTTP sidecar around `signal-cli`, allowing Signal integration without locking the engine process to the Signal config directory. |

```mermaid
flowchart LR
    User[User / Channel] --> Commander

    subgraph Engine["hexegg-engine (.NET 10)"]
        Commander --> Host
        Host --> Thinker
        Thinker --> Archivist
        Thinker --> Plugins
        Host --> Queue[(SQLite Queue)]
        Queue --> Adapters[Channel Adapters]
    end

    subgraph Sidecars
        LiteLLM[hexegg-litellm]
        Qdrant[(hexegg-qdrant)]
        Unstructured[hexegg-unstructured]
        Signal[hexegg-signal]
        Indexer[hexegg-indexer]
    end

    Thinker --> LiteLLM
    Archivist --> Qdrant
    Indexer --> LiteLLM
    Indexer --> Qdrant
    Indexer --> Unstructured
    Adapters --> Signal
```

## Data Stores

| Store | Implementation | Notes |
|-------|----------------|-------|
| Runtime configuration | JSON overlay under the data directory | Loaded after appsettings and before environment overrides. |
| Onboarding state | JSON under the data directory | Gates channel and scheduler startup. |
| Sessions | JSON files under `data/sessions` | Created per channel/sender. |
| Wiki memory | Markdown files with frontmatter under `data/wiki` | Structured by 5W1H dimensions. |
| Message queue | SQLite `messagequeue.db` | Wraps an in-memory queue for recovery across restarts. |
| Vector index | Qdrant collection, default `hexegg_knowledge` | Populated by the indexer and queried by Archivist/tools. |
| Logs | Rolling Serilog files under `data/logs` | Also emitted to console. |
