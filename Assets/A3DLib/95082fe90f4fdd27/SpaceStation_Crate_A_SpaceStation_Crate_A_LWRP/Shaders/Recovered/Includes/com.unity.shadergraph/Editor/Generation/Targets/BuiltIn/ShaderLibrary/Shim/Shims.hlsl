#ifndef UNITY_SHIMS_INCLUDED
#define UNITY_SHIMS_INCLUDED

// This file serves as the shim between the legacy cginc files that required for the built-in pipeline and the core srp library.
// For the built-in RP to work correctly, all the lighting in the cginc files is necessary, but there's a lot of utility
// required (especially for shader graph) in the core SRP library. There are also some duplicate symbols and other complications.
// This set of files helps to bridge the gap by hiding and redefining some symbols and other helpful declarations.

#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

// Duplicate define in Macros.hlsl
#if defined (TRANSFORM_TEX)
#undef TRANSFORM_TEX
#endif

#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.shadergraph/Editor/Generation/Targets/BuiltIn/ShaderLibrary/Shim/HLSLSupportShim.hlsl"
#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.shadergraph/Editor/Generation/Targets/BuiltIn/ShaderLibrary/Shim/InputsShim.hlsl"
#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.shadergraph/Editor/Generation/Targets/BuiltIn/ShaderLibrary/Shim/SurfaceShaderProxy.hlsl"

#include "UnityShaderVariables.cginc"
#include "UnityCG.cginc"
#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.shadergraph/Editor/Generation/Targets/BuiltIn/ShaderLibrary/Shim/UnityShadowLibraryShim.hlsl"
#include "UnityShaderUtilities.cginc"
#include "Lighting.cginc"
#include "UnityPBSLighting.cginc"

#include "Assets/SpaceStation_Crate_A_SpaceStation_Crate_A_LWRP/Shaders/Recovered/Includes/com.unity.shadergraph/Editor/Generation/Targets/BuiltIn/ShaderLibrary/Shim/AutoLightShim.hlsl"

#ifdef POINT
#   define COPY_FROM_LIGHT_COORDS(dest, src) dest = src._LightCoord
#   define COPY_TO_LIGHT_COORDS(dest, src) dest._LightCoord.xyz = src.xyz
#endif

#ifdef SPOT
#   define COPY_FROM_LIGHT_COORDS(dest, src) dest = src._LightCoord.xyz
#   define COPY_TO_LIGHT_COORDS(dest, src) dest._LightCoord.xyz = src.xyz
#endif

#ifdef DIRECTIONAL
#   define COPY_FROM_LIGHT_COORDS(dest, src)
#   define COPY_TO_LIGHT_COORDS(dest, src)
#endif

#ifdef POINT_COOKIE
#   define COPY_FROM_LIGHT_COORDS(dest, src) dest = src._LightCoord.xyz
#   define COPY_TO_LIGHT_COORDS(dest, src) dest._LightCoord.xyz = src.xyz
#endif

#ifdef DIRECTIONAL_COOKIE
#   define COPY_FROM_LIGHT_COORDS(dest, src) dest = float3(src._LightCoord.xy, 1)
#   define COPY_TO_LIGHT_COORDS(dest, src) dest._LightCoord.xy = src.xy
#endif

#endif // UNITY_SHIMS_INCLUDED
