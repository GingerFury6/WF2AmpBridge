# WF2AmpBridge

A small Windows bridge that makes **Wreckfest 2 Dedicated Server** work much better with **CubeCoders AMP**.

`WF2AmpBridge` starts the Wreckfest 2 server, attaches to its console, forwards server output back to AMP, and allows commands entered in AMP to be sent directly to the server console.

---

## Why this exists

The Wreckfest 2 dedicated server does not behave like a typical console application when launched through AMP.

In practice this leads to problems such as:

- no useful live console output in AMP
- no direct command forwarding
- awkward shutdown handling
- poor usability compared to other GenericModule-based servers

`WF2AmpBridge` solves that by acting as a small wrapper between AMP and the actual `Wreckfest2.exe` process.

---

## Features

- starts `Wreckfest2.exe` directly
- bridges **server console output** back into AMP
- forwards **AMP console commands** to the Wreckfest 2 server
- supports clean shutdown workflows
- keeps process lifetime tied together more reliably
- works with a custom AMP GenericModule template

---

## Current status

At the moment the bridge successfully handles:

- launching the server
- console output forwarding
- command forwarding
- shutdown via console command
- stable runtime operation inside AMP

Known limitation:

- CPU / RAM monitoring in AMP may still show the wrapper process instead of the actual game server process depending on AMP GenericModule behavior

---

## Requirements

- Windows
- .NET 8 Runtime / SDK
- Wreckfest 2 Dedicated Server files
- CubeCoders AMP using GenericModule

---

## Project structure

```text
WF2AmpBridge/
├─ WF2AmpBridge.sln
├─ WF2AmpBridge.csproj
├─ Program.cs
├─ Wf2Launcher.cs
├─ Wf2ConsoleFollower.cs
├─ ConsoleInjector.cs
├─ ParentBridge.cs
├─ JobObjectManager.cs
├─ ...