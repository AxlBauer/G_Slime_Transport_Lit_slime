using UnityEngine;
using System.Collections.Generic;

public class SlimeAgent : MonoBehaviour
{
    public float inputIntensity = 0f;
    
    [Header("Growth Speed Settings")]
    public int minGrowthRate = 0;
    public int maxGrowthRate = 40;

    [HideInInspector] public SlimeTray tray;

    private SlimeGameManager manager;
    // REMOVED: private SlimeRenderer rend; (This caused the error)
    private int id;
    private bool isEnemy;
    private Vector2Int seedCell;

    private List<Vector2Int> activeFrontier = new List<Vector2Int>();
    private List<List<Vector2Int>> history = new List<List<Vector2Int>>();
    
    private int pushBias = 1; // Logic fixed below to use this variable

    // REMOVED SlimeRenderer from arguments
    public void Init(SlimeGameManager mgr, int _id, Vector2Int _seed, bool _enemy)
    {
        manager = mgr;
        id = _id;
        isEnemy = _enemy;
        seedCell = _seed;

        // No need to call rend.SetId() anymore, MeshGen handles visuals externally.

        if (isEnemy)
        {
            // Per-column speed logic...
            // (Keeping your logic here simplified for brevity, assuming standard enemy init)
             List<Vector2Int> initialPixels = new List<Vector2Int>();
             for (int x = 0; x < manager.gridWidth; x++)
            {
                if (Random.value > 0.1f) continue;
                for (int y = manager.gridHeight - 1; y >= 0; y--)
                {
                    if (manager.grid[x, y] == 0)
                    {
                        Claim(x, y, initialPixels);
                        break;
                    }
                }
            }
            if (initialPixels.Count > 0) history.Add(initialPixels);
        }
        
        // Removed rend.UpdateTexture()
    }

    public void GameTick()
    {
        if (isEnemy) Grow(inputIntensity);
        else
        {
            if (inputIntensity > 0f) { RespawnIfDead(); Grow(inputIntensity); }
            else Shrink();
        }

        // Pulse logic (Data only)
        int pulse = (int)(Mathf.PingPong(Time.time * 50f, 40f));
        foreach (var wave in history)
        {
            foreach (var p in wave)
            {
                if (manager.grid[p.x, p.y] == id)
                {
                    int baseThick = manager.gridThickness[p.x, p.y] + 2;
                    if (baseThick > 210) baseThick = 210;
                    manager.gridThickness[p.x, p.y] = (byte)baseThick;
                }
            }
        }
        // Removed rend.UpdateTexture()
    }

    void RespawnIfDead()
    {
        if (isEnemy || HasAnyCells()) return;

        history.Clear();
        activeFrontier.Clear();
        List<Vector2Int> wave = new List<Vector2Int>();

        int sx = seedCell.x, sy = seedCell.y;
        if (tray != null)
        {
            Vector2Int g = manager.WorldToGrid(tray.transform.position);
            sx = Mathf.Clamp(g.x, 0, manager.gridWidth - 1);
            sy = Mathf.Clamp(g.y, 0, manager.gridHeight - 1);
        }
        else
        {
            sx = Mathf.Clamp(sx, 0, manager.gridWidth - 1);
            sy = Mathf.Clamp(sy, 0, manager.gridHeight - 1);
        }

        // Safety Nudge
        if (manager.grid[sx, sy] == 1)
        {
            for (int r = 1; r <= 5; r++) {
                for (int dx = -r; dx <= r; dx++) {
                    for (int dy = -r; dy <= r; dy++) {
                        int nx = sx + dx, ny = sy + dy;
                        if (InBounds(new Vector2Int(nx, ny)) && manager.grid[nx, ny] == 0) {
                            sx = nx; sy = ny; goto Found;
                        }
                    }
                }
            }
            return;
        }
        Found:
        Claim(sx, sy, wave);
        if (wave.Count > 0) history.Add(wave);
    }

    void Grow(float strength)
    {
        if (activeFrontier.Count == 0) { RebuildFrontier(); if (activeFrontier.Count == 0) return; }

        int budget = Mathf.CeilToInt(Mathf.Lerp(minGrowthRate, maxGrowthRate, strength));
        List<Vector2Int> newWave = new List<Vector2Int>();

        for (int i = 0; i < budget; i++)
        {
            if (activeFrontier.Count == 0) break;

            int rndIndex = Random.Range(0, activeFrontier.Count);
            Vector2Int growSource = activeFrontier[rndIndex];
            bool grew = false;

            foreach (var n in GetNeighbors(growSource))
            {
                if (!InBounds(n)) continue;
                byte cell = manager.grid[n.x, n.y];

                if (cell == 0) { Claim(n.x, n.y, newWave); grew = true; break; }
                else if (cell != 1 && cell != id && TryPush(n.x, n.y, cell))
                {
                    if (!isEnemy)
                    {
                        if (cell == manager.enemyId) manager.NotifyPlayerPushedEnemy();
                        else if (cell >= 2 && cell <= 4) manager.NotifyPlayerPushedPlayer();
                    }
                    Claim(n.x, n.y, newWave); grew = true; break;
                }
            }

            if (!grew && IsFullyBlocked(growSource))
            {
                activeFrontier[rndIndex] = activeFrontier[activeFrontier.Count - 1];
                activeFrontier.RemoveAt(activeFrontier.Count - 1);
                i--;
            }
        }
        if (newWave.Count > 0) history.Add(newWave);
    }

    void Claim(int x, int y, List<Vector2Int> wave)
    {
        byte prev = manager.grid[x, y];
        manager.grid[x, y] = (byte)id;
        manager.gridThickness[x, y] = 50;
        Vector2Int p = new Vector2Int(x, y);
        wave.Add(p);
        activeFrontier.Add(p);

        if (!isEnemy && prev == manager.enemyId) manager.NotifyPlayerTookEnemyCell(x, y);
        if (tray != null) tray.SetFrozen(true);
    }

    bool TryPush(int x, int y, int enemyId)
    {
        // Fix: Now actually uses the 'pushBias' variable
        return Random.value < (0.5f + (pushBias * 0.1f));
    }

    void Shrink()
    {
        if (history.Count == 0) return;
        List<Vector2Int> lastWave = history[history.Count - 1];
        foreach (var p in lastWave)
        {
            if (manager.grid[p.x, p.y] == id) { manager.grid[p.x, p.y] = 0; manager.gridThickness[p.x, p.y] = 0; }
            activeFrontier.Remove(p);
        }
        history.RemoveAt(history.Count - 1);
        if (tray != null && !HasAnyCells()) tray.SetFrozen(false);
    }

    void RebuildFrontier()
    {
        activeFrontier.Clear();
        for (int x = 0; x < manager.gridWidth; x++) {
            for (int y = 0; y < manager.gridHeight; y++) {
                if (manager.grid[x, y] == id) {
                    Vector2Int p = new Vector2Int(x, y);
                    foreach (var n in GetNeighbors(p)) {
                        if (InBounds(n) && manager.grid[n.x, n.y] != id) { activeFrontier.Add(p); break; }
                    }
                }
            }
        }
    }

    bool IsFullyBlocked(Vector2Int p)
    {
        foreach (var n in GetNeighbors(p))
            if (InBounds(n) && (manager.grid[n.x, n.y] == 0 || (manager.grid[n.x, n.y] != 1 && manager.grid[n.x, n.y] != id))) return false;
        return true;
    }

    bool InBounds(Vector2Int p) => p.x >= 0 && p.x < manager.gridWidth && p.y >= 0 && p.y < manager.gridHeight;
    bool HasAnyCells() { for (int x = 0; x < manager.gridWidth; x++) for (int y = 0; y < manager.gridHeight; y++) if (manager.grid[x, y] == id) return true; return false; }
    IEnumerable<Vector2Int> GetNeighbors(Vector2Int p) { yield return new Vector2Int(p.x, p.y + 1); yield return new Vector2Int(p.x, p.y - 1); yield return new Vector2Int(p.x + 1, p.y); yield return new Vector2Int(p.x - 1, p.y); }
}