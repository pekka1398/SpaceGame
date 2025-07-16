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


Project Overview
Development of a space simulation game with focus on realistic orbital mechanics and trajectory visualization, inspired by the Principia mod for Kerbal Space Program (KSP).
Technical Architecture
Core Components

Simulation Backend: Rust-based n-body physics simulation with FFI interface
Unity Frontend: C# visualization and UI layer
Custom Line Rendering: Principia-inspired mesh-based trajectory drawing system

Data Flow
Rust Simulation (n-body physics) 
    ↓ FFI calls
SimulationManager.cs (Unity time management)
    ↓ position queries  
OrbitManager.cs (trajectory data)
    ↓ point arrays
CustomLineRenderer.cs (mesh generation)
    ↓ rendering
Unity Graphics Pipeline
Key Technical Implementations
1. Custom Line Rendering System
Problem: Unity's LineRenderer is inefficient for complex orbital trajectories
Solution: Custom mesh-based rendering inspired by Principia mod

Mesh Generation: Convert trajectory points to MeshTopology.LineStrip
Dynamic Meshes: mesh.MarkDynamic() for frequent updates
No Shared Buffers: Simplified approach, each trail has own mesh
Material System: Configurable colors and materials

csharppublic class CustomLineRenderer : MonoBehaviour {
    public void SetPoints(List<Vector3> points);
    private void GenerateLineMesh();
}
2. Incremental Trail Updates
Problem: Original implementation recalculated entire trails every frame (~29,000 DLL calls per body)
Solution: Three-zone incremental update system

Zone 1: Extend past trail backwards from oldest point
Zone 2: Update current position boundary between past/future
Zone 3: Extend future trail forwards from furthest point

Performance Improvement: ~29,000 → ~10-50 DLL calls per body per frame
csharpprivate struct TrajectoryPoint {
    public Vector3 position;
    public double simTime;
}
3. Time Management System
csharp// SimulationManager.cs - Global time tracking
void FixedUpdate() {
    current_gametime_by_second += Time.fixedDeltaTime * timeScale;
    current_gametime_by_sim_time = current_gametime_by_second / SECONDS_PER_YEAR * SIM_TIME_UNITS_PER_YEAR;
}
4. FFI Interface
csharp[DllImport("spacegame_nbody")]
private static extern ulong simulation_get_positions_at_time(
    IntPtr simPtr, 
    double t, 
    [Out] FfiVec3[] out_positions, 
    ulong len
);
Development Phases
Phase 1: Core Functionality (Demo 1)

Basic UI Framework - Display orbital information
Complete Solar System - Real planetary parameters and data
Orbital Analysis (Rust-side) - Periapsis, apoapsis, nodes, eccentricity, orbital velocity, altitude
Improved N-body Algorithms - Better simulation accuracy and interpolation
Spacecraft System - Basic vessel objects and maneuvers
Visual Effects - Textured planets instead of solid colored spheres
Trajectory Rendering Optimization - Performance improvements, occlusion culling
Parameter Tuning - User experience optimization

Phase 2: Advanced Features (Post-Demo 1)
Branching Decision Point:
Option A: Advanced Astrodynamics Software

Reference frame transformations
Asynchronous multi-threading
Advanced n-body algorithms
Professional orbital mechanics tools

Option B: Complete Space Game

Spacecraft control systems (first/third person)
Planetary terrain and surface exploration
Character control and EVA systems
Base building and resource management

Option C: Hybrid Approach

Lightweight spacecraft control (3D flight)
Basic planetary surfaces (no complex terrain)
Simple first-person perspective
Focus on orbital mechanics gameplay

Technical Challenges Solved
1. Unity Update() Execution Order
Issue: Multiple scripts using Update() with undefined execution order
Solution:

Use different update methods: FixedUpdate() for simulation, Update() for visuals, LateUpdate() for camera
Script Execution Order settings in Unity
Manual execution management where needed

2. Performance Optimization
Original Performance Issues:

Full trail recalculation every frame
Massive memory allocations
Thousands of redundant DLL calls

Optimized Performance:

Incremental updates with time-stamped points
Efficient memory management
Minimal DLL calls for new data only

3. Principia-Style Rendering
Analysis of Principia's Approach:

Custom GLLines system with specialized shaders
Shared vertex buffers for memory efficiency
Direct mesh submission to graphics pipeline
Advanced visual effects (fading, dashing, transparency gradients)

Simplified Implementation:

Individual meshes per trail (easier maintenance)
Basic solid line rendering with future extensibility
Standard Unity materials and shaders

Current Status

✅ Custom line rendering system implemented
✅ Incremental trail update system designed
✅ Performance optimization completed
⏳ Ready for Phase 1 implementation

Future Considerations

Scalability: System designed to handle multiple celestial bodies efficiently
Extensibility: Architecture allows for advanced visual effects and features
Performance: Foundation set for multi-threading and further optimization
Modularity: Clear separation between simulation (Rust) and visualization (Unity) layers

This project successfully combines realistic orbital mechanics simulation with efficient real-time visualization, creating a foundation for either advanced astrodynamics software or a complete space simulation game.