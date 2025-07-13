# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

SpaceGame is a high-performance N-body gravitational simulation system with Unity integration. The project implements a producer-consumer architecture where Rust handles physics computation and Unity consumes the results for visualization.

## Build Commands

**Build Rust library and copy to Unity:**
```powershell
./build.ps1
```

**Build Rust library only:**
```bash
cd SpaceGame-NBody
cargo build --release
```

**Check Rust code without building:**
```bash
cd SpaceGame-NBody
cargo check
```

## Architecture

### Core Components

**Rust Library (`SpaceGame-NBody/`):**
- `lib.rs`: Main entry point, re-exports FFI functions
- `physics.rs`: Core N-body simulation engine with tiered memory optimization
- `ffi.rs`: C-compatible interface layer for Unity integration

**Unity Project (`SpaceGame-Unity/`):**
- Consumes the Rust DLL via P/Invoke
- Located in `Assets/Plugins/spacegame_nbody.dll`

### Simulation Architecture

The system uses a **tiered simulation core** with three capacity levels:
- Planetary systems: up to 20 bodies
- Solar systems: up to 100 bodies  
- Clusters: up to 10,000 bodies

**Memory-efficient design:**
- Automatic tier selection based on body count
- Generic `SimulationCore<N>` parameterized by maximum bodies
- Public `Simulation` enum dispatches to appropriate tier

### Producer-Consumer Model

**Producer (Rust):**
- `simulation_prolong_trajectory(t_target)`: Extends trajectory calculation to target time
- Maintains piecewise polynomial trajectory buffer
- Runs physics integration and stores interpolatable results

**Consumer (Unity):**
- `simulation_get_positions_at_time(t)`: Queries interpolated positions
- Drives time progression and visualization
- Can request trajectory extension when buffer runs low

### Physics Implementation

**Integration:** Simple Euler method with configurable timestep
**Units:** Solar masses, AU distance, Sim_Time = 1/(2π) years (G=1.0)
**Interpolation:** 5th-degree polynomial fitting over 16-point buffers
**Safety:** Softening parameter prevents singularities in close encounters

### FFI Safety

All C interface functions include:
- Comprehensive panic handling with `catch_unwind`
- Null pointer validation
- Memory management via `Box` allocation
- Extensive debug logging

## Development Notes

**Rust Edition:** Uses Rust 2024 edition
**FFI Functions:** Must use `#[unsafe(no_mangle)]` syntax (not `#[no_mangle]`)
**Dependencies:** Uses `glam` crate for 3D vector mathematics
**Build Target:** Produces `cdylib` for Unity P/Invoke integration

**Current Implementation Status:**
- ✅ Basic N-body simulation with tiered optimization
- ✅ FFI interface with safety wrappers
- ✅ Polynomial trajectory interpolation
- ✅ Producer-consumer foundation
- 🚧 Async/threading architecture (planned)
- 🚧 Dynamic time warp adjustment (planned)
- 🚧 Lookahead buffer management (planned)

## Git Workflow

Current branch: `feature/ephemeris`
Main branch: `master`

The project follows a feature branch workflow with develop/master branching strategy as outlined in the README.md.