//! SpaceGame N-Body Simulation Library
//!
//! 這個函式庫提供了 N 體萬有引力模擬的核心邏輯，
//! 並透過 FFI (Foreign Function Interface) 暴露出 C API，
//! 以便在 Unity 等外部環境中呼叫。

mod physics;
mod ffi;
mod orbit_analysis;

// 將 FFI 模組中的所有公開項目 (我們所有的 extern "C" 函式) 
// 重新匯出到函式庫的根命名空間下，這樣連結器才能找到它們。
pub use ffi::*;
pub use physics::JointTrajectoryForSingleBody;