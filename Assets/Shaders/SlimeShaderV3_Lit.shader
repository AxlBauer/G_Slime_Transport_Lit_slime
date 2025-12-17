Shader "Custom/SlimeShaderV3_Lit"
{
    Properties
    {
        _MainTex ("Mask Texture", 2D) = "white" {}
        _ObstacleTex ("Obstacle Map", 2D) = "black" {}

        _Color ("Slime Color", Color) = (0,1,0,1)
        _ColorDark ("Dark Color", Color) = (0,0.5,0,1)
        _EdgeColor ("Edge Glow Color", Color) = (0.5,1,0.5,1)

        _Cutoff ("Cutoff", Range(0,1)) = 0.1
        _Smoothness ("Edge Smoothness", Range(0.01, 0.2)) = 0.05
        _Bevel ("Bevel Strength", Range(0, 5)) = 2.0

        // NEW: real lighting controls
        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0,2)) = 1

        _Metallic ("Metallic", Range(0,1)) = 0
        _Gloss ("Smoothness (Wetness)", Range(0,1)) = 0.9
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,0)

        _PulseSpeed ("Pulse Speed", Range(0, 10)) = 1.5
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows alpha:fade
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _ObstacleTex;
        sampler2D _NormalMap;
        float4 _MainTex_TexelSize;

        fixed4 _Color;
        fixed4 _ColorDark;
        fixed4 _EdgeColor;
        float _Cutoff;
        float _Smoothness;
        float _Bevel;

        half _Metallic;
        half _Gloss;
        half _NormalStrength;
        half4 _EmissionColor;
        float _PulseSpeed;

        struct Input
        {
            float2 uv_MainTex;
        };

        // EXACT SAME obstacle rule as your working shader:
        float IsObstacle(float2 uv)
        {
            fixed4 obs = tex2D(_ObstacleTex, uv);
            return (obs.r > 0.5 && obs.g < 0.4 && obs.b < 0.4) ? 1.0 : 0.0;
        }

        // Smoothed sampling that respects obstacle boundaries (like your current shader)
        float SampleSmooth(float2 uv, float radius)
        {
            if (IsObstacle(uv) > 0.5) return 0;

            float sum = 0;
            float total = 0;

            for (int x = -2; x <= 2; x++)
            {
                for (int y = -2; y <= 2; y++)
                {
                    float2 offset = float2(x, y) * _MainTex_TexelSize.xy * radius;
                    float2 sampleUV = uv + offset;

                    if (IsObstacle(sampleUV) > 0.5) continue;

                    float weight = 1.0 / (1.0 + length(float2(x, y)));
                    sum += tex2D(_MainTex, sampleUV).r * weight;
                    total += weight;
                }
            }

            return (total > 0) ? sum / total : 0;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;

            // If the current pixel is obstacle, don’t draw
            if (IsObstacle(uv) > 0.5) clip(-1);

            // Use your smoothed mask sampling
            float val = SampleSmooth(uv, 1.5);

            float alpha = smoothstep(_Cutoff, _Cutoff + _Smoothness, val);
            if (alpha < 0.01) clip(-1);

            // Base slime color like your shader
            float thickness = saturate(val * 1.5);
            fixed3 baseCol = lerp(_Color.rgb, _ColorDark.rgb, thickness * 0.5);

            // Bevel normal from mask gradient (gives “shape”)
            float delta = 0.006;
            float r = SampleSmooth(uv + float2(delta, 0), 1.0);
            float l = SampleSmooth(uv + float2(-delta, 0), 1.0);
            float u = SampleSmooth(uv + float2(0, delta), 1.0);
            float d = SampleSmooth(uv + float2(0, -delta), 1.0);

            float3 bevelN = normalize(float3((l - r) * _Bevel, (d - u) * _Bevel, 1.0));

            // Detail normal map for micro highlights
            float3 nTex = UnpackNormal(tex2D(_NormalMap, uv));
            nTex.xy *= _NormalStrength;
            nTex = normalize(nTex);

            // Combine normals (simple but effective)
            o.Normal = normalize(float3(bevelN.xy + nTex.xy, bevelN.z));

            // Edge glow + pulse (keeps your vibe)
            float edge = smoothstep(_Cutoff + _Smoothness, _Cutoff, val);
            float pulse = 1.0 + sin(_Time.y * _PulseSpeed * 2) * 0.05;

            o.Albedo = baseCol * pulse;
            o.Metallic = _Metallic;
            o.Smoothness = _Gloss;

            o.Emission = (_EdgeColor.rgb * edge * 0.3) + _EmissionColor.rgb;
            o.Alpha = alpha * 0.92;
        }
        ENDCG
    }

    FallBack "Transparent/Diffuse"
}