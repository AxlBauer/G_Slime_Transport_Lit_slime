using UnityEngine;

[RequireComponent(typeof(ParticleSystem))]
public class SlimeDropper : MonoBehaviour
{
    [Header("Settings")]
    public SlimeGameManager manager;
    public int slimeID = 2; 
    
    [Header("Drip Behavior")]
    [Range(0, 50)] public int scansPerFrame = 20; // Increased for more frequent drips
    [Range(0f, 1f)] public float dripChance = 0.4f; // Increased chance
    public float yOffset = -0.2f; 
    
    // NEW: Force particles to be in FRONT of the 3D mesh (Mesh is usually at -1 to -2)
    public float zPosition = -2.5f; 

    private ParticleSystem ps;
    private ParticleSystem.EmitParams emitParams;

    public void Init(SlimeGameManager mgr, int id, Color c)
    {
        manager = mgr;
        slimeID = id;
        ps = GetComponent<ParticleSystem>();
        var main = ps.main;
        main.startColor = c; 
    }

    void Start()
    {
        if (!ps) ps = GetComponent<ParticleSystem>();
        if (!manager) manager = FindObjectOfType<SlimeGameManager>();
    }

    void Update()
    {
        if (!manager || manager.grid == null) return;

        // Scan random columns
        for (int i = 0; i < scansPerFrame; i++)
        {
            int x = Random.Range(0, manager.gridWidth);
            
            // Scan from BOTTOM up to find the lowest hanging slime pixel
            for (int y = 0; y < manager.gridHeight; y++)
            {
                if (manager.grid[x, y] == slimeID)
                {
                    // Check if it's actually an overhang (pixel below is empty)
                    // This prevents dripping from the middle of a solid block
                    if (y > 0 && manager.grid[x, y-1] != 0) break; 

                    if (Random.value < dripChance)
                    {
                        SpawnDrip(x, y);
                    }
                    break; // Found the bottom, stop scanning this column
                }
            }
        }
    }

    void SpawnDrip(int gridX, int gridY)
    {
        // 1. Calculate World Position
        float worldHeight = 10.8f;
        float aspect = 1.77f;
        
        if (manager) {
            SpriteRenderer bg = manager.GetComponentInChildren<SpriteRenderer>();
            if (bg == null && GameObject.Find("Background_House"))
                bg = GameObject.Find("Background_House").GetComponent<SpriteRenderer>();
            if (bg) {
                worldHeight = bg.bounds.size.y;
                if(bg.bounds.size.y > 0) aspect = bg.bounds.size.x / bg.bounds.size.y;
            }
        }

        float worldWidth = worldHeight * aspect;
        float cellW = worldWidth / manager.gridWidth;
        float cellH = worldHeight / manager.gridHeight;
        float startX = -worldWidth / 2f;
        float startY = -worldHeight / 2f;

        Vector3 pos = new Vector3(
            startX + (gridX * cellW), 
            startY + (gridY * cellH) + yOffset, 
            zPosition // <--- NEW: Force Z position
        );

        // 2. DEBUG VISUALIZATION (Look for red lines in Scene View!)
        Debug.DrawRay(pos, Vector3.down * 0.5f, Color.red, 0.5f);

        // 3. Emit
        emitParams.position = pos;
        emitParams.startSize = Random.Range(0.05f, 0.15f);
        emitParams.startColor = Color.white; 
        ps.Emit(emitParams, 1);
    }
}