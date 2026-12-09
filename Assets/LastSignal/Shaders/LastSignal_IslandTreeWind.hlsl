#ifndef LASTSIGNAL_ISLAND_TREE_WIND_INCLUDED
#define LASTSIGNAL_ISLAND_TREE_WIND_INCLUDED

// ============================================================================
// LAST SIGNAL — Realistic GPU Coastal Forest Wind (Unity 6 HDRP)
// Works 100% reliably on ALL GPU-instanced Terrain trees AND Scene trees!
//   • Layer 1: Slow traveling ocean-breeze waves & elliptical canopy sway (roots 100% fixed!)
//   • Layer 2: Independent branch bounce (zero seam separation between bark & branches!)
//   • Layer 3: Delicate individual leaf/needle cluster flutter modulated by rolling gusts!
// ============================================================================

// Driven every frame by IslandWindController.cs via Shader.SetGlobalVector (never hijacked by SpeedTreeWind CBUFFER!)
float4 _LastSignal_WindDirStrength;        // xyz = world wind dir, w = gust strength [0..1]
float4 _LastSignal_WindParams;             // x = crownPhase, y = crownSwayMeters, z = branchPhase, w = branchSwayMeters
float4 _LastSignal_LeafWindParams;         // x = leafPhase, y = leafFlutterMeters, z = leafFreqScale, w = persistentLean

float4 _LastSignal_WindDirStrengthHistory;
float4 _LastSignal_WindParamsHistory;
float4 _LastSignal_LeafWindParamsHistory;

float LastSignal_Hash12(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

void LastSignalTreeWind_float(
    float3 vPos,
    float3 vNormal,
    float4 vTexcoord0,
    float4 vTexcoord1,
    float4 vTexcoord2,
    float4 vTexcoord3,
    int iWindQuality,
    bool bBillboard,
    bool bHistory,
    out float3 outPos)
{
    outPos = vPos;

    if (iWindQuality == 0)
    {
        return;
    }

    float4 dirStrength = bHistory ? _LastSignal_WindDirStrengthHistory : _LastSignal_WindDirStrength;
    float4 windParams  = bHistory ? _LastSignal_WindParamsHistory      : _LastSignal_WindParams;
    float4 leafParams  = bHistory ? _LastSignal_LeafWindParamsHistory  : _LastSignal_LeafWindParams;

    // Gentle automatic fallback breeze if IslandWindController hasn't run yet (e.g. Scene View preview!)
    if (dirStrength.w <= 0.0001)
    {
        float tFallback = _Time.y - (bHistory ? 0.016 : 0.0);
        dirStrength = float4(0.5736, 0.0, 0.8192, 0.55);
        windParams  = float4(tFallback * 0.85, 0.34, tFallback * 1.55, 0.11);
        leafParams  = float4(tFallback * 3.10, 0.055, 1.0, 0.14);
    }

    float3 windDirWS = dirStrength.xyz;
    float windLen = length(windDirWS);
    if (windLen < 0.0001)
    {
        return;
    }
    windDirWS /= windLen;
    float windStrength = saturate(dirStrength.w);

    // Per-tree world origin so every tree sways organically at its own unique phase + traveling coastal gust waves!
    float4x4 objToWorld = GetObjectToWorldMatrix();
    float3 treeOriginWS = GetAbsolutePositionWS(float3(objToWorld[0].w, objToWorld[1].w, objToWorld[2].w));
    float treeHash = LastSignal_Hash12(floor(treeOriginWS.xz * 2.0) * 0.5);

    // Convert world wind direction & cross-wind direction into this tree's local object space (NaN-safe!)
    float3 rawDirOS = TransformWorldToObjectDir(windDirWS);
    rawDirOS.y = 0.0;
    float windOSLen = length(rawDirOS);
    float3 windDirOS = (windOSLen > 0.0001) ? (rawDirOS / windOSLen) : float3(1.0, 0.0, 0.0);
    float3 crossDirOS = float3(-windDirOS.z, 0.0, windDirOS.x);

    // Traveling ocean-to-forest gust wave across the island terrain
    float crownPhase = windParams.x;
    float spatialWave = dot(treeOriginWS.xz, windDirWS.xz) * 0.036 - crownPhase * 0.92;
    float gustWave01 = 0.5 + 0.5 * (sin(spatialWave) * 0.65 + sin(spatialWave * 1.618 + treeHash * 6.2831) * 0.35);
    float localStrength = windStrength * (0.58 + 0.62 * gustWave01);

    // ==================== LAYER 1: SLOW GRACEFUL TRUNK & CANOPY SWAY ====================
    // Rooted 100% solid at ground (y <= 0.35m moves 0.0mm), arcs naturally higher up the crown!
    float hNorm = saturate((vPos.y - 0.35) / 14.5);
    float bendMask = hNorm * hNorm;

    float swayPrimary = sin(crownPhase + treeHash * 6.2831 + spatialWave * 0.35) * 0.65
                      + sin(crownPhase * 1.53 + treeHash * 12.566) * 0.35;
    float swayCross   = cos(crownPhase * 0.77 + treeHash * 9.424) * 0.32;

    float crownAmp = windParams.y * localStrength;
    float persistentLean = leafParams.w * windStrength * (0.45 + 0.55 * gustWave01);

    float3 pos = vPos;
    float origLen = length(pos);

    pos += windDirOS * ((swayPrimary * crownAmp + persistentLean) * bendMask);
    pos += crossDirOS * (swayCross * crownAmp * bendMask);

    // Gently preserve trunk arc length so tall trees bend like real timber instead of rubber stretching!
    float newLen = length(pos);
    if (origLen > 0.01 && newLen > 0.01)
    {
        float3 arcPreserved = pos * (origLen / newLen);
        pos = lerp(pos, arcPreserved, 0.65 * bendMask);
    }

    if (bBillboard)
    {
        outPos = pos;
        return;
    }

    // ==================== LAYER 2: INDEPENDENT ORGANIC BRANCH SWAY ====================
    // Identical radial mask on both Bark & Branch shaders -> zero seam detachment at trunk joints!
    float radial = length(vPos.xz);
    float branchMask = saturate((radial - 0.35) / 2.2) * saturate((vPos.y - 1.2) / 3.0);

    float3 approxVertWS = treeOriginWS + vPos;
    float branchPhase = windParams.z;
    float branchSeed = dot(approxVertWS, float3(0.41, 0.29, 0.47)) + treeHash * 6.2831;

    float branchBobY = sin(branchPhase + branchSeed) * 0.65 + sin(branchPhase * 1.71 + branchSeed * 1.3) * 0.35;
    float branchSide = cos(branchPhase * 0.88 + branchSeed * 0.9);
    float branchAmp  = windParams.w * localStrength * branchMask;

    pos.y += branchBobY * branchAmp * 0.65;
    pos   += windDirOS * (branchSide * branchAmp * 0.85);
    pos   += crossDirOS * (branchBobY * branchAmp * 0.38);

    // ==================== LAYER 3: DELICATE INDIVIDUAL LEAF / NEEDLE FLUTTER ====================
    // SpeedTree8 packs leaf/frond animation weights into UV3 (vTexcoord3) — solid bark has UV3 == 0!
    float uv3LeafWeight = saturate((abs(vTexcoord3.x) + abs(vTexcoord3.y)) * 12.0);
    // Also allow gentle flutter at outermost canopy tips even if a sub-mesh uses small UV3 values
    float leafMask = max(uv3LeafWeight, saturate((radial - 0.95) / 2.4) * 0.45) * saturate(vPos.y / 1.8);

    if (leafMask > 0.001)
    {
        float leafPhase = leafParams.x;
        float leafFreq  = max(0.3, leafParams.z);
        float leafAmp   = leafParams.y * (0.45 + 0.85 * localStrength) * leafMask;

        // Per-leaf-cluster phase using local position + UV anchor so neighboring leaf cards flutter independently!
        float leafSeed = dot(vPos, float3(2.35, 1.85, 2.75)) + vTexcoord1.z * 3.1 + vTexcoord2.w * 2.7 + treeHash * 6.2831;

        float flutterA = sin(leafPhase * leafFreq + leafSeed);
        float flutterB = cos(leafPhase * leafFreq * 1.63 + leafSeed * 1.47);
        float flutterC = sin(leafPhase * leafFreq * 2.27 - leafSeed * 0.83);

        float3 safeNorm = (length(vNormal) > 0.001) ? normalize(vNormal) : float3(0.0, 1.0, 0.0);
        float3 leafOffset =
            safeNorm   * (flutterA * 0.55 + flutterC * 0.25) +
            windDirOS  * (flutterB * 0.50 + 0.15 * gustWave01) +
            crossDirOS * (flutterC * 0.35);

        pos += leafOffset * leafAmp;
    }

    outPos = pos;
}

void LastSignalTreeWind_half(
    half3 vPos,
    half3 vNormal,
    half4 vTexcoord0,
    half4 vTexcoord1,
    half4 vTexcoord2,
    half4 vTexcoord3,
    int iWindQuality,
    bool bBillboard,
    bool bHistory,
    out half3 outPos)
{
    float3 res;
    LastSignalTreeWind_float(
        (float3)vPos,
        (float3)vNormal,
        (float4)vTexcoord0,
        (float4)vTexcoord1,
        (float4)vTexcoord2,
        (float4)vTexcoord3,
        iWindQuality,
        bBillboard,
        bHistory,
        res);
    outPos = (half3)res;
}

#endif // LASTSIGNAL_ISLAND_TREE_WIND_INCLUDED
