using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SlimeMeshGen : MonoBehaviour
{
    [Header("Configuration")]
    public SlimeGameManager manager;
    public int slimeID = 2; // Set this to 2 for P1, 3 for P2, 5 for Enemy, etc.
    
    [Header("3D Settings")]
    public float heightScale = 1.0f; // How "fat" the slime is
    [Range(1, 10)] public int smoothingIterations = 4; // Higher = Smoother blobs
    public float meshZOffset = 0f; // Push back/forward to layer slimes

    // Internal
    private Mesh mesh;
    private List<Vector3> verts = new List<Vector3>();
    private List<int> tris = new List<int>();
    private List<Vector2> uvs = new List<Vector2>();
    
    // Data Buffers
    private float[,] heightMap;
    private float[,] smoothMap;

    void Start()
    {
        if (!manager) manager = FindObjectOfType<SlimeGameManager>();
        
        mesh = new Mesh();
        mesh.MarkDynamic(); // Optimize for frequent updates
        GetComponent<MeshFilter>().mesh = mesh;
        
        // Initialize buffers
        heightMap = new float[manager.gridWidth, manager.gridHeight];
        smoothMap = new float[manager.gridWidth, manager.gridHeight];
    }

    void Update()
    {
        if (!manager || manager.grid == null) return;
        GenerateMesh();
    }

    void GenerateMesh()
    {
        int w = manager.gridWidth;
        int h = manager.gridHeight;
        
        // 1. Read Data
        // We assume 10.8 is the world height of the screen
        float worldHeight = 10.8f;
        float aspect = 1.77f; 
        
        // Try to get exact aspect from background
        SpriteRenderer bg = manager.GetComponentInChildren<SpriteRenderer>(); 
        if(bg == null && GameObject.Find("Background_House")) 
            bg = GameObject.Find("Background_House").GetComponent<SpriteRenderer>();
        if (bg) {
            worldHeight = bg.bounds.size.y;
            aspect = bg.bounds.size.x / bg.bounds.size.y;
        }

        float worldWidth = worldHeight * aspect;
        float cellW = worldWidth / w;
        float cellH = worldHeight / h;
        float startX = -worldWidth / 2f;
        float startY = -worldHeight / 2f;

        // 2. Build Heightmap
        for (int x = 0; x < w; x++) {
            for (int y = 0; y < h; y++) {
                // Only pull height if this cell belongs to ME
                if (manager.grid[x,y] == slimeID) {
                    // Base height (20) + Age (thickness)
                    float val = 20f + manager.gridThickness[x,y];
                    heightMap[x, y] = val;
                } else {
                    heightMap[x, y] = 0f;
                }
            }
        }

        // 3. Smooth Heightmap (The "Blobby" Step)
        for(int i=0; i<smoothingIterations; i++) SmoothHeights(w, h);

        // 4. Build Geometry
        verts.Clear();
        tris.Clear();
        uvs.Clear();

        // We create vertices for every active cell, but ONLY generate triangles
        // if the cell is visible. This removes the "Full Plane".
        
        // Optimization: A Dictionary map might be cleaner, but a direct mapping is faster.
        // We will generate a sparse mesh. 
        // Simple approach: Iterate cells, if height > 0, generate a quad.
        // To make it smooth (shared vertices), we need a grid of vertices.
        
        // Let's generate the FULL vertex grid (cheap), but only add TRIANGLES for active cells.
        // Unused vertices will just hang out at Z=0 and be invisible without triangles.
        
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                // Position
                float wx = startX + (x * cellW);
                float wy = startY + (y * cellH);
                
                // Z Height (Negative comes towards camera)
                // We apply a curve (Mathf.Pow) to make it rounder like a droplet
                float hVal = heightMap[x,y] / 255f; 
                float z = -(Mathf.Pow(hVal, 0.5f) * heightScale); 
                
                verts.Add(new Vector3(wx, wy, z + meshZOffset));
                uvs.Add(new Vector2((float)x/w, (float)y/h));
            }
        }

        // Generate Triangles
        for (int y = 0; y < h - 1; y++)
        {
            for (int x = 0; x < w - 1; x++)
            {
                // Check heights of the 4 corners
                float h1 = heightMap[x, y];
                float h2 = heightMap[x+1, y];
                float h3 = heightMap[x, y+1];
                float h4 = heightMap[x+1, y+1];

                // If ALL corners are zero, don't draw this quad.
                // This creates the cutout effect!
                if (h1 < 1f && h2 < 1f && h3 < 1f && h4 < 1f) continue;

                int i = y * w + x;
                
                // Quad Logic
                tris.Add(i);
                tris.Add(i + w);
                tris.Add(i + 1);

                tris.Add(i + 1);
                tris.Add(i + w);
                tris.Add(i + w + 1);
            }
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        
        // This calculates smooth lighting normals for us
        mesh.RecalculateNormals(); 
    }

    void SmoothHeights(int w, int h)
    {
        for (int x = 1; x < w - 1; x++) {
            for (int y = 1; y < h - 1; y++) {
                // Box Blur
                float avg = (
                    heightMap[x,y] * 2f + // Weight center more
                    heightMap[x+1,y] + heightMap[x-1,y] +
                    heightMap[x,y+1] + heightMap[x,y-1] +
                    heightMap[x+1,y+1] + heightMap[x-1,y-1] +
                    heightMap[x+1,y-1] + heightMap[x-1,y+1]
                ) / 10f;
                smoothMap[x,y] = avg;
            }
        }
        // Swap
        var temp = heightMap;
        heightMap = smoothMap;
        smoothMap = temp;
    }
}