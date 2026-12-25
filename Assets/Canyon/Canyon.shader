// Built-in Render Pipeline port of TeamDemo's URP "Canyon/StoneAndLeaf" shader.
// Property names are kept identical so the 24 MAT_*.mat files (and the Canyon prefab
// that references them by GUID) keep working without touching a single material.
Shader "Canyon/StoneAndLeaf" {
    Properties {
        _BaseMap("Albedo",2D)="white"{}
        [Normal] _NormalTex("Normal",2D)="bump"{}
        _Tint("Linear tint",Vector)=(1,1,1,1)
        _Cutoff("Coverage",Range(0,1))=0
        _Glow("Lamp",Float)=0
        _Soil("Ground mix",Float)=0
        [HideInInspector] _BaseColor("Base",Color)=(1,1,1,1)
        [HideInInspector] _Cull("Cull",Float)=0
    }
    SubShader {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow alphatest:_Cutoff
        #pragma target 3.5

        sampler2D _BaseMap;
        sampler2D _NormalTex;
        fixed4 _Tint;
        half _Glow;
        half _Soil;

        struct Input {
            float2 uv_BaseMap;
            float3 worldPos;
            fixed4 color : COLOR;
        };

        void surf(Input IN, inout SurfaceOutputStandard o) {
            fixed4 c = tex2D(_BaseMap, IN.uv_BaseMap);
            fixed3 baseCol = c.rgb * _Tint.rgb * IN.color.rgb;
            // soil / dirt streak blend (same numbers as the URP original)
            fixed bare = saturate((c.r - c.g) * 19 + .34) * _Soil;
            baseCol = lerp(baseCol, baseCol * fixed3(1.17, 1.01, .88) + fixed3(.115, .074, .035), bare);
            // distance haze to the abyss on the far side of the canyon
            half haze = max(smoothstep(1, 19, -IN.worldPos.y) * .78,
                            smoothstep(21, 40, IN.worldPos.z * .831 + IN.worldPos.x * .556) * .60);
            baseCol = lerp(baseCol, fixed3(.053, .139, .198), haze);
            o.Albedo = baseCol;
            o.Emission = baseCol * _Glow;
            fixed3 n = UnpackNormal(tex2D(_NormalTex, IN.uv_BaseMap));
            n.xy *= .44;
            o.Normal = normalize(n);
            o.Alpha = c.a;
            o.Metallic = 0;
            o.Smoothness = 0;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
