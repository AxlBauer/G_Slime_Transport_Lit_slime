using UnityEngine;
using System.Collections.Generic;

[ExecuteAlways] // <--- This lets you see changes in Scene View without pressing Play!
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SlimeMeshGen : MonoBehaviour
{
    [Header("Configuration")]
    public SlimeGameManager manager;
    public int slimeID = 2; 
    
    [Header("3D Shape")]
    public float heightScale = 1.0f; 
    [Range(1, 10)] public int smoothingIterations = 4; // Lower = Faster
    public float meshZOffset = 0.5f; // Push slightly in front of background

    [Header("Visual Quality")]
    [Range(1, 3)] 
    [Tooltip("Keep at 1 for best performance. 2 or 3 is heavy.")]
    public int meshResolution = 2; // Default to 1 (Fast)

    [Header("Fit Correction")]
    [Range(0f, 30f)] public float edgeErosion = 20.0f; 

    private Mesh mesh;
    private List<Vector3> verts = new List<Vector3>();
    private List<int> tris = new List<int>();
    private List<Vector2> uvs = new List<Vector2>();
    
    // Buffers
    private float[,] heightMap;
    private float[,] smoothMap;

    void Start()
    {
        if (!manager) manager = FindObjectOfType<SlimeGameManager>();
        
        // Create mesh if missing
        if(mesh == null) {
            mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; 
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().mesh = mesh;
        }
        
        // Init buffers
        InitBuffers();
    }

    void OnEnable() {
        if (!manager) manager = FindObjectOfType<SlimeGameManager>();
        InitBuffers();
    }

    void InitBuffers() {
        if (manager && manager.gridWidth > 0) {
            heightMap = new float[manager.gridWidth, manager.gridHeight];
            smoothMap = new float[manager.gridWidth, manager.gridHeight];
        }
    }

    void Update()
    {
        // Safety: Don't run if things aren't ready
        if (!manager || manager.grid == null || heightMap == null) return;
        
        // In Editor mode, only update occasionally to save battery/cpu
        if (!Application.isPlaying) {
            // Re-init if grid size changed
            if (heightMap.GetLength(0) != manager.gridWidth) InitBuffers();
        }

        GenerateMesh();
    }

    void GenerateMesh()
    {
        int simW = manager.gridWidth;
        int simH = manager.gridHeight;
        
        // 1. Prepare Simulation Data
        bool hasData = false;
        for (int x = 0; x < simW; x++) {
            for (int y = 0; y < simH; y++) {
                if (manager.grid[x,y] == slimeID) {
                    heightMap[x, y] = 20f + manager.gridThickness[x,y];
                    hasData = true;
                } else {
                    heightMap[x, y] = 0f;
                }
            }
        }

        // Optimization: If no slime, clear mesh and stop
        if (!hasData) {
            if (mesh.vertexCount > 0) mesh.Clear();
            return;
        }

        // 2. Smooth
        for(int i=0; i<smoothingIterations; i++) SmoothHeights(simW, simH);

        // 3. Generate Mesh
        verts.Clear(); tris.Clear(); uvs.Clear();

        // Calculate World Dimensions safely
        float worldHeight = 10.8f;
        float aspect = 1.77f; 
        
        if (manager) {
            SpriteRenderer bg = manager.GetComponentInChildren<SpriteRenderer>(); 
            if(bg == null && GameObject.Find("Background_House")) 
                bg = GameObject.Find("Background_House").GetComponent<SpriteRenderer>();
            
            if (bg != null) {
                worldHeight = bg.bounds.size.y;
                if(bg.bounds.size.y > 0) aspect = bg.bounds.size.x / bg.bounds.size.y;
            }
        }

        float worldWidth = worldHeight * aspect;
        float startX = -worldWidth / 2f;
        float startY = -worldHeight / 2f;

        int meshW = (simW - 1) * meshResolution + 1;
        int meshH = (simH - 1) * meshResolution + 1;
        
        float cellW = worldWidth / (simW - 1);
        float cellH = worldHeight / (simH - 1);

        for (int y = 0; y < meshH; y++)
        {
            for (int x = 0; x < meshW; x++)
            {
                float simX = x / (float)meshResolution;
                float simY = y / (float)meshResolution;

                // Interpolate height
                float hValRaw = GetHeightBilinear(simX, simY, simW, simH);
                float erodedHeight = Mathf.Max(0, hValRaw - edgeErosion);

                // Position
                float wx = startX + (simX * cellW);
                float wy = startY + (simY * cellH);
                
                // Z Curve (negative comes towards camera)
                float hNorm = erodedHeight / 255f; 
                float z = -(Mathf.Pow(hNorm, 0.5f) * heightScale); 
                
                verts.Add(new Vector3(wx, wy, z - meshZOffset));
                uvs.Add(new Vector2(simX / simW, simY / simH));
            }
        }

        // 4. Triangles
        for (int y = 0; y < meshH - 1; y++)
        {
            for (int x = 0; x < meshW - 1; x++)
            {
                int i = y * meshW + x;
                
                // Skip empty space (Optimization)
                // We check if all 4 corners are "flat" (z close to offset)
                if (verts[i].z > -meshZOffset - 0.01f && 
                    verts[i+1].z > -meshZOffset - 0.01f && 
                    verts[i+meshW].z > -meshZOffset - 0.01f &&
                    verts[i+meshW+1].z > -meshZOffset - 0.01f) 
                    continue;

                tris.Add(i); tris.Add(i + meshW); tris.Add(i + 1);
                tris.Add(i + 1); tris.Add(i + meshW); tris.Add(i + meshW + 1);
            }
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals(); 
    }

    void SmoothHeights(int w, int h)
    {
        for (int x = 1; x < w - 1; x++) {
            for (int y = 1; y < h - 1; y++) {
                float avg = (
                    heightMap[x,y] * 4f + 
                    heightMap[x+1,y] + heightMap[x-1,y] +
                    heightMap[x,y+1] + heightMap[x,y-1]
                ) / 8f;
                smoothMap[x,y] = avg;
            }
        }
        var temp = heightMap; heightMap = smoothMap; smoothMap = temp;
    }

    float GetHeightBilinear(float x, float y, int w, int h)
    {
        int x0 = Mathf.Clamp((int)x, 0, w - 2);
        int y0 = Mathf.Clamp((int)y, 0, h - 2);
        int x1 = x0 + 1;
        int y1 = y0 + 1;

        float tx = x - x0;
        float ty = y - y0;

        float top = Mathf.Lerp(heightMap[x0, y0], heightMap[x1, y0], tx);
        float bot = Mathf.Lerp(heightMap[x0, y1], heightMap[x1, y1], tx);

        return Mathf.Lerp(top, bot, ty);
    }
}