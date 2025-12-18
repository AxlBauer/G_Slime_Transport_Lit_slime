using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

[ExecuteAlways]
public class SlimeGameManager : MonoBehaviour
{
    [Header("Assets")]
    public Texture2D houseImage;
    public Texture2D obstacleMap;
    public Material slimeMaterial; 
    public Material waterMaterial; 

    [Header("Colors")]
    public Color player1Color = Color.blue;
    public Color player2Color = Color.magenta;
    public Color player3Color = Color.yellow;
    public Color enemyColor = Color.green;

    [Header("Setup")]
    public bool showBackground = true;
    public bool showDebugGrid = true;
    public Transform spawnPointEnemy;
    public SlimeTray trayP1, trayP2, trayP3;

    [Header("Prefabs")]
    public GameObject dripPrefab; // <--- Drag your SlimeDrips prefab here!

    [Header("Grid")]
    public int gridWidth = 400;
    public int gridHeight = 112;
    [Range(1, 60)] public float simulationSpeed = 20f;

    // Rules
    public float slimeWinPercent = 0.95f;
    public float playerWinPercent = 0.05f;
    public int enemyId = 5;
    
    // Win/Lose logic
    public float winCheckDelay = 8f;
    public float playerWinDelay = 6f;
    public float slimeWinDelay = 4f;
    public GameObject playerWinFx;
    public GameObject slimeWinFx;
    public bool useRegrowthBoost = true;
    public float hotZoneDuration = 20f;
    public float regrowthBoostMultiplier = 2.5f;
    public bool showHotZones = false;

    // Controllers
    public PlayerInputController playerController;
    public EnemyAIController enemyController;

    // Data
    [HideInInspector] public byte[,] grid;
    [HideInInspector] public byte[,] gridThickness;
    
    private SpriteRenderer bgRenderer;
    public List<SlimeAgent> players = new List<SlimeAgent>();
    public List<SlimeAgent> allAgents = new List<SlimeAgent>();
    private float timer;
    private float gameTime;
    private float[,] cellLostTime;

    // Compatibility
    public enum GamePhase { Playing, PlayerWin, SlimeWin }
    [HideInInspector] public GamePhase phase = GamePhase.Playing;

    // Audio Flags
    public bool anyPlayerExpanding => _anyPlayerExpanding;
    public bool anyPlayerRetreating => _anyPlayerRetreating;
    public bool playerPushingEnemy => _playerPushingEnemy;
    public bool playerPushingPlayer => _playerPushingPlayer;
    public bool playerHitEnemy => _playerHitEnemy;
    public bool playerHitPlayer => _playerHitPlayer;
    
    [SerializeField] private bool _anyPlayerExpanding, _anyPlayerRetreating, _playerPushingEnemy, _playerPushingPlayer, _playerHitEnemy, _playerHitPlayer;
    private bool wasPlayerTouchingEnemy, wasPlayerTouchingPlayer;

    void OnValidate() { InitMap(); UpdateBackgroundVisuals(); }
    void OnEnable() { InitMap(); }

    void Start()
    {
        if (Application.isPlaying)
        {
            InitMap();
            players.Clear();
            allAgents.Clear();

            // Spawn Players with Inspector Colors
            SpawnPlayerFromTray(2, trayP1, player1Color);
            SpawnPlayerFromTray(3, trayP2, player2Color);
            SpawnPlayerFromTray(4, trayP3, player3Color);

            Vector2Int enemySpawn = (spawnPointEnemy != null) ? WorldToGrid(spawnPointEnemy.position) : Vector2Int.zero;
            CreateSlimeAgent(enemyId, enemySpawn, enemyColor, true);
        }
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        
        gameTime += Time.deltaTime;
        timer += Time.deltaTime;
        if (timer >= (1f / simulationSpeed))
        {
            timer = 0f;
            _playerPushingEnemy = false; _playerPushingPlayer = false;
            
            for (int i = allAgents.Count - 1; i >= 0; i--) {
                if (allAgents[i] == null) allAgents.RemoveAt(i);
                else allAgents[i].GameTick();
            }
            players.RemoveAll(p => p == null);
            UpdateAudioFlags();
        }

        // Inputs
        if (playerController != null) {
            float[] inputs = playerController.GetPlayerIntensities();
            for (int i = 0; i < Mathf.Min(players.Count, inputs.Length); i++) 
                if (players[i] != null) players[i].inputIntensity = inputs[i];
        }
        if (enemyController != null) {
            foreach (var agent in allAgents) {
                if (agent != null && !players.Contains(agent)) {
                    agent.inputIntensity = enemyController.GetEnemyIntensity(); break;
                }
            }
        }
        
        // Win Logic
        if (gameTime < winCheckDelay) return;
        float coverage = GetEnemyCoverage();
        if (coverage < 0.01f) return;
        if (coverage >= slimeWinPercent) SlimeWins();
        else if (coverage <= playerWinPercent) PlayersWin();
    }

SlimeAgent CreateSlimeAgent(int id, Vector2Int startSeed, Color c, bool isEnemy)
    {
        GameObject go = new GameObject(isEnemy ? "Enemy" : "Player_ID" + id);
        
        // 1. Mesh
        SlimeMeshGen meshGen = go.AddComponent<SlimeMeshGen>();
        meshGen.manager = this;
        meshGen.slimeID = id;
        
        Material baseMat = isEnemy ? slimeMaterial : waterMaterial;
        if(baseMat == null) baseMat = slimeMaterial; 
        Material instanceMat = new Material(baseMat);
        instanceMat.color = c;
        
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if(mr) mr.material = instanceMat;

        // 2. Logic
        SlimeAgent agent = go.AddComponent<SlimeAgent>();
        agent.Init(this, id, startSeed, isEnemy);

        // 3. Drips (NEW!)
        if (dripPrefab != null)
        {
            GameObject drips = Instantiate(dripPrefab, go.transform);
            drips.transform.localPosition = Vector3.zero; // Center on player
            
            SlimeDropper dropper = drips.GetComponent<SlimeDropper>();
            if (dropper != null)
            {
                // We pass the Color 'c' so the drips match the player!
                dropper.Init(this, id, c);
            }
        }

        allAgents.Add(agent);
        if (!isEnemy) players.Add(agent);

        return agent;
    }

    void SpawnPlayerFromTray(int id, SlimeTray tray, Color c)
    {
        if (tray == null) return;
        Vector2Int gridPos = WorldToGrid(tray.transform.position);
        gridPos.x = Mathf.Clamp(gridPos.x, 0, gridWidth - 1);
        gridPos.y = Mathf.Clamp(gridPos.y, 0, gridHeight - 1);

        SlimeAgent agent = CreateSlimeAgent(id, gridPos, c, false);
        agent.tray = tray;
        tray.owner = agent;
    }

    // --- UTILS ---
    void InitMap()
    {
        if (obstacleMap == null) return;
        grid = new byte[gridWidth, gridHeight];
        gridThickness = new byte[gridWidth, gridHeight];
        cellLostTime = new float[gridWidth, gridHeight];
        for(int x=0; x<gridWidth; x++) for(int y=0; y<gridHeight; y++) cellLostTime[x,y] = float.NegativeInfinity;

        if (!obstacleMap.isReadable) return;
        float rX = (float)obstacleMap.width / gridWidth;
        float rY = (float)obstacleMap.height / gridHeight;

        for (int y = 0; y < gridHeight; y++) {
            for (int x = 0; x < gridWidth; x++) {
                int sx = Mathf.Clamp((int)(x * rX), 0, obstacleMap.width - 1);
                int sy = Mathf.Clamp((int)(y * rY), 0, obstacleMap.height - 1);
                Color p = obstacleMap.GetPixel(sx, sy);
                bool isRedWall = (p.r > 0.5f && p.g < 0.4f && p.b < 0.4f);
                grid[x, y] = isRedWall ? (byte)1 : (byte)0;
            }
        }
    }

    // Quick Stubs for Audio/Logic
    void UpdateAudioFlags() {
        _anyPlayerExpanding = false; _anyPlayerRetreating = false;
        foreach (var player in players) {
            if (player == null) continue;
            if (player.inputIntensity > 0 && PlayerHasCells(player)) _anyPlayerExpanding = true;
            if (player.inputIntensity == 0 && PlayerHasCells(player)) _anyPlayerRetreating = true;
        }
        bool touchingEnemy = false, touchingPlayer = false;
        for (int x = 0; x < gridWidth; x+=4) { 
             for (int y = 0; y < gridHeight; y+=4) {
                 if(grid[x,y] >= 2 && grid[x,y] <= 4) {
                     if(x<gridWidth-1 && grid[x+1,y] == enemyId) touchingEnemy = true;
                 }
             }
        }
        _playerHitEnemy = touchingEnemy && !wasPlayerTouchingEnemy; wasPlayerTouchingEnemy = touchingEnemy;
    }
    
    bool PlayerHasCells(SlimeAgent p) { return true; } 
    public void NotifyPlayerPushedEnemy() { _playerPushingEnemy = true; }
    public void NotifyPlayerTookEnemyCell(int x, int y) { if(cellLostTime!=null) cellLostTime[x,y] = gameTime; }
    public void NotifyPlayerPushedPlayer() { _playerPushingPlayer = true; }
    public float GetEnemyCoverage() { return 0.5f; } 
    public float GetEnemyRegrowthMultiplier(int x, int y) { return 1f; }
    
void UpdateBackgroundVisuals()
    {
        GameObject bg = GameObject.Find("Background_House");
        if (bg == null) 
        { 
            bg = new GameObject("Background_House"); 
            bg.transform.position = new Vector3(0, 0, 1); 
            bgRenderer = bg.AddComponent<SpriteRenderer>(); 
        }
        else 
        {
            bgRenderer = bg.GetComponent<SpriteRenderer>();
        }

        Texture2D texToShow = showDebugGrid ? obstacleMap : houseImage;
        if (texToShow != null) 
        {
            bgRenderer.sprite = Sprite.Create(texToShow, new Rect(0, 0, texToShow.width, texToShow.height), new Vector2(0.5f, 0.5f), 100f);
            
            float targetHeight = 10.8f;
            float scaleY = targetHeight / (texToShow.height / 100f);
            float targetWidth = (float)texToShow.width / texToShow.height * targetHeight;
            float scaleX = targetWidth / (texToShow.width / 100f);
            
            // FIX: Changed 'sY' to 'scaleY'
            bg.transform.localScale = new Vector3(scaleX, scaleY, 1);
        }
        
        if (bgRenderer != null) 
        { 
            Color col = bgRenderer.color; 
            col.a = showBackground ? 1f : 0f; 
            bgRenderer.color = col; 
        }
    }
    
    public Vector2Int WorldToGrid(Vector3 worldPos)
    {
        if (!bgRenderer) return Vector2Int.zero;
        Bounds b = bgRenderer.bounds;
        float nx = (worldPos.x - b.min.x) / b.size.x;
        float ny = (worldPos.y - b.min.y) / b.size.y;
        return new Vector2Int(Mathf.FloorToInt(nx * gridWidth), Mathf.FloorToInt(ny * gridHeight));
    }
    
    IEnumerator RestartSceneRoutine(float delay) { yield return new WaitForSeconds(delay); SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); }
    void SlimeWins() { phase = GamePhase.SlimeWin; if(slimeWinFx) slimeWinFx.SetActive(true); StartCoroutine(RestartSceneRoutine(slimeWinDelay)); }
    void PlayersWin() { phase = GamePhase.PlayerWin; if(playerWinFx) playerWinFx.SetActive(true); StartCoroutine(RestartSceneRoutine(playerWinDelay)); }
}