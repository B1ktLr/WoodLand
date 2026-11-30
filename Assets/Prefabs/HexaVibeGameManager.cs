using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class ActivePiece
{
    public int Id;
    public PlayerOwner Owner;
    public int CellId;
    public GameObject Instance;
}

public class HexaVibeGameManager : MonoBehaviour
{
    public static HexaVibeGameManager Instance { get; private set; }

    [Header("Mod de Joc & Balansare (2-3 Min / Partidă)")]
    public bool vsAI = true;
    [Range(1, 3)] public int guaranteedSpawnUpToPieces = 2; // <= 2 piese proprii -> 100% spawn garantat
    [Range(4, 8)] public int maxFreePieces = 5;             // Plafon maxim de piese libere pe tablă
    [Range(0f, 1f)] public float forkSpawnChance = 0.80f;
    [Range(0f, 1f)] public float barSpawnChance = 0.15f;
    [Range(0f, 0.5f)] public float forkDispersionChance = 0.15f;
    public int maxTowerHeight = 3;

    [Header("Prefab-uri & Referințe Scenă")]
    public GameObject triangleCellPrefab;
    public GameObject absorbingZonePrefab;
    public GameObject piecePrefab;
    public BoardSideInteractable sideBarPrefab;
    public Transform boardContainer;

    [Header("Culori Piese & Turnuri")]
    public Color whitePieceColor = new Color(0.97f, 0.98f, 0.99f);
    public Color blackPieceColor = new Color(0.06f, 0.09f, 0.16f);
    public Color activeZoneColor = new Color(0.06f, 0.85f, 0.55f, 0.75f);
    public Color sealedZoneColor = new Color(0.96f, 0.62f, 0.04f, 0.90f);

    public PlayerOwner CurrentPlayer { get; private set; } = PlayerOwner.White;
    public int TurnNumber { get; private set; } = 1;
    public float ElapsedTime { get; private set; }
    public bool IsAnimating { get; private set; }
    public bool IsGameOver { get; private set; }
    public int FreePiecesCount => _pieces.Count;
    public IReadOnlyList<AbsorbingZoneData> Zones => _zones;

    public event Action OnGameStateChanged;
    public event Action<PlayerOwner, int, int> OnGameEnded;

    private List<TriCellData> _grid;
    private List<HexSideData> _sides;
    private List<AbsorbingZoneData> _zones = new List<AbsorbingZoneData>();
    private readonly Dictionary<int, SpriteRenderer> _zoneVisuals = new Dictionary<int, SpriteRenderer>();
    private readonly Dictionary<int, BoardSideInteractable> _sideVisuals = new Dictionary<int, BoardSideInteractable>();
    private readonly List<ActivePiece> _pieces = new List<ActivePiece>();
    private int _nextPieceId = 1;
    private AudioSource _audioSource;
    private Sprite _fallbackZoneSprite;

    private class MoveUnit
    {
        public List<ActivePiece> Pieces;
        public int DirIndex;
        public int Steps;
        public Vector2 StartPoint;
    }

    private void Awake()
    {
        Instance = this;
        _audioSource = gameObject.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _fallbackZoneSprite = CreateCircleRingSprite(128);
    }

    private void Start()
    {
        BuildBoardVisuals();
        StartNewGame();
    }

    private void Update()
    {
        if (!IsGameOver)
        {
            ElapsedTime += Time.deltaTime;
        }
    }

    private void BuildBoardVisuals()
    {
        if (boardContainer == null)
        {
            boardContainer = new GameObject("BoardContainer").transform;
        }

        _grid = HexGridMath.BuildTriangularRing();
        _sides = HexGridMath.BuildHexSides();

        foreach (var cell in _grid)
        {
            GameObject go = Instantiate(triangleCellPrefab, cell.Center, Quaternion.identity, boardContainer);
            go.name = $"Cell_{cell.Key}";
            if (!cell.IsUp) go.transform.rotation = Quaternion.Euler(0, 0, 180f);

            // Contrast subtil între triunghiurile SUS și JOS pentru lizibilitate
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sortingOrder = 0;
                sr.color = cell.IsUp
                    ? new Color(0.10f, 0.15f, 0.24f)
                    : new Color(0.13f, 0.19f, 0.30f);
            }
        }

        foreach (var side in _sides)
        {
            Vector2 dir = HexGridMath.Directions[side.DirectionIndex];
            Vector2 mid = (side.V1 + side.V2) * 0.5f - dir * 0.45f;
            float angle = Mathf.Atan2(side.V2.y - side.V1.y, side.V2.x - side.V1.x) * Mathf.Rad2Deg;

            BoardSideInteractable bar = Instantiate(sideBarPrefab, mid, Quaternion.Euler(0, 0, angle), boardContainer);
            bar.name = $"Side_{side.Label}";
            bar.Initialize(side);
            _sideVisuals[side.Id] = bar;
        }
    }

    public void StartNewGame()
    {
        StopAllCoroutines();

        foreach (var p in _pieces)
        {
            if (p.Instance != null) Destroy(p.Instance);
        }
        _pieces.Clear();

        foreach (var zv in _zoneVisuals.Values)
        {
            if (zv != null) Destroy(zv.gameObject);
        }
        _zoneVisuals.Clear();

        foreach (Transform child in boardContainer)
        {
            if (child.name.StartsWith("Piece_") || child.name.StartsWith("Zone_"))
                Destroy(child.gameObject);
        }

        CurrentPlayer = PlayerOwner.White;
        TurnNumber = 1;
        ElapsedTime = 0f;
        IsAnimating = false;
        IsGameOver = false;
        _nextPieceId = 1;

        AssignAbsorbingZones();
        SpawnInitialPieces();
        OnGameStateChanged?.Invoke();
    }

    private void AssignAbsorbingZones()
    {
        foreach (var c in _grid) c.AbsorbingZoneId = -1;
        _zones = new List<AbsorbingZoneData>();

        Vector2[] targets =
        {
            new Vector2(-1.65f,  1.35f), // NV
            new Vector2( 1.65f,  1.35f), // NE
            new Vector2(-1.65f, -1.35f), // SV
            new Vector2( 1.65f, -1.35f)  // SE
        };

        var used = new HashSet<int>();
        for (int i = 0; i < targets.Length; i++)
        {
            TriCellData best = _grid
                .Where(c => !used.Contains(c.Id))
                .OrderBy(c => Vector2.Distance(c.Center, targets[i]))
                .First();

            used.Add(best.Id);
            best.AbsorbingZoneId = i;
            _zones.Add(new AbsorbingZoneData { Id = i, Name = $"Turn {i + 1}", CellId = best.Id });

            // Creăm vizualul Zonei Absorbante (folosind prefab-ul dacă există, sau sprite-ul procedural)
            GameObject zObj;
            if (absorbingZonePrefab != null)
            {
                zObj = Instantiate(absorbingZonePrefab, (Vector3)best.Center + Vector3.back * 0.05f, Quaternion.identity, boardContainer);
            }
            else
            {
                zObj = new GameObject($"Zone_{i + 1}");
                zObj.transform.SetParent(boardContainer);
                zObj.transform.position = (Vector3)best.Center + Vector3.back * 0.05f;
                zObj.transform.localScale = new Vector3(0.62f, 0.62f, 1f);
                var addedSr = zObj.AddComponent<SpriteRenderer>();
                addedSr.sprite = _fallbackZoneSprite;
            }

            zObj.name = $"Zone_{i + 1}";
            var sr = zObj.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                if (sr.sprite == null) sr.sprite = _fallbackZoneSprite;
                sr.sortingOrder = 3; // Mereu deasupra triunghiurilor tablei (0) și sub piese (5+)
                sr.color = activeZoneColor;
                _zoneVisuals[i] = sr;
            }
        }
    }

    private void SpawnInitialPieces()
    {
        var occupied = new HashSet<int>(_zones.Select(z => z.CellId));
        Vector2[] whitePos = { new Vector2(0f, 2.9f), new Vector2(-2.5f, -1.45f), new Vector2(2.5f, -1.45f) };
        Vector2[] blackPos = { new Vector2(0f, -2.9f), new Vector2(-2.5f, 1.45f), new Vector2(2.5f, 1.45f) };

        foreach (var pos in whitePos)
        {
            var cell = _grid.Where(c => !occupied.Contains(c.Id)).OrderBy(c => Vector2.Distance(c.Center, pos)).First();
            occupied.Add(cell.Id);
            CreatePiece(PlayerOwner.White, cell.Id);
        }

        foreach (var pos in blackPos)
        {
            var cell = _grid.Where(c => !occupied.Contains(c.Id)).OrderBy(c => Vector2.Distance(c.Center, pos)).First();
            occupied.Add(cell.Id);
            CreatePiece(PlayerOwner.Black, cell.Id);
        }
    }

    private ActivePiece CreatePiece(PlayerOwner owner, int cellId)
    {
        TriCellData cell = _grid[cellId];
        GameObject go = Instantiate(piecePrefab, (Vector3)cell.Center + Vector3.back * 0.1f, Quaternion.identity, boardContainer);
        go.name = $"Piece_{_nextPieceId}";
        if (!cell.IsUp) go.transform.rotation = Quaternion.Euler(0, 0, 180f);

        var sr = go.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            sr.sortingOrder = 5;
            sr.color = owner == PlayerOwner.White ? whitePieceColor : blackPieceColor;
        }

        var piece = new ActivePiece { Id = _nextPieceId++, Owner = owner, CellId = cellId, Instance = go };
        _pieces.Add(piece);
        return piece;
    }

    public void TryExecuteStrike(int sideId, StrikeType strikeType)
    {
        if (IsAnimating || IsGameOver) return;
        HexSideData side = _sides[sideId];
        if (side.Owner != CurrentPlayer) return;

        StartCoroutine(ExecuteStrikeRoutine(side, strikeType));
    }

    private IEnumerator ExecuteStrikeRoutine(HexSideData side, StrikeType strikeType)
    {
        IsAnimating = true;
        if (_sideVisuals.TryGetValue(side.Id, out var barVisual)) barVisual.PlayStrikePunch();
        PlayBeep(strikeType == StrikeType.Bar ? 220f : 340f, 0.12f);

        int baseDir = side.DirectionIndex;
        var sealedCellIds = new HashSet<int>(_zones.Where(z => z.IsLocked).Select(z => z.CellId));

        var groups = _pieces.GroupBy(p => p.CellId).ToList();
        var units = new List<MoveUnit>();

        foreach (var grp in groups)
        {
            List<ActivePiece> groupPieces = grp.ToList();
            Vector2 startPt = _grid[grp.Key].Center;

            if (strikeType == StrikeType.Bar)
            {
                units.Add(new MoveUnit
                {
                    Pieces = groupPieces,
                    DirIndex = baseDir,
                    Steps = groupPieces.Count > 1 ? 1 : 2,
                    StartPoint = startPt
                });
            }
            else
            {
                for (int i = 0; i < groupPieces.Count; i++)
                {
                    int chosenDir = baseDir;
                    if (groupPieces.Count > 1)
                    {
                        int[] offsets = { 0, 1, 5 };
                        chosenDir = (baseDir + offsets[i % offsets.Length]) % 6;
                    }
                    else if (UnityEngine.Random.value < forkDispersionChance)
                    {
                        chosenDir = (baseDir + (UnityEngine.Random.value < 0.5f ? 1 : 5)) % 6;
                    }

                    units.Add(new MoveUnit
                    {
                        Pieces = new List<ActivePiece> { groupPieces[i] },
                        DirIndex = chosenDir,
                        Steps = 3,
                        StartPoint = startPt
                    });
                }
            }
        }

        int maxSteps = units.Count > 0 ? units.Max(u => u.Steps) : 0;

        for (int step = 1; step <= maxSteps; step++)
        {
            bool anyMoved = false;
            var targets = new Dictionary<ActivePiece, Vector3>();

            foreach (var unit in units)
            {
                if (unit.Pieces.Count == 0 || step > unit.Steps) continue;

                int currId = unit.Pieces[0].CellId;
                int nextId = HexGridMath.ComputeSingleStepIntuitive(_grid, currId, unit.DirIndex, unit.StartPoint, sealedCellIds);
                if (nextId == currId)
                {
                    unit.Steps = 0;
                    continue;
                }

                anyMoved = true;
                TriCellData targetCell = _grid[nextId];

                for (int idx = 0; idx < unit.Pieces.Count; idx++)
                {
                    ActivePiece p = unit.Pieces[idx];
                    p.CellId = nextId;
                    p.Instance.transform.rotation = Quaternion.Euler(0, 0, targetCell.IsUp ? 0f : 180f);
                    targets[p] = (Vector3)targetCell.Center + Vector3.up * (idx * 0.12f) + Vector3.back * 0.1f;
                }
            }

            if (anyMoved)
            {
                PlayBeep(420f + step * 45f, 0.04f);
                float elapsed = 0f;
                float duration = 0.14f;
                var startPositions = targets.Keys.ToDictionary(p => p, p => p.Instance.transform.position);

                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    foreach (var kvp in targets)
                    {
                        if (kvp.Key.Instance != null)
                            kvp.Key.Instance.transform.position = Vector3.Lerp(startPositions[kvp.Key], kvp.Value, t);
                    }
                    yield return null;
                }

                foreach (var unit in units)
                {
                    if (unit.Pieces.Count == 0) continue;
                    TriCellData cell = _grid[unit.Pieces[0].CellId];
                    if (cell.AbsorbingZoneId != -1)
                    {
                        AbsorbingZoneData zone = _zones[cell.AbsorbingZoneId];
                        if (!zone.IsLocked)
                        {
                            while (unit.Pieces.Count > 0 && zone.Stack.Count < maxTowerHeight)
                            {
                                ActivePiece absorbed = unit.Pieces[0];
                                unit.Pieces.RemoveAt(0);
                                zone.Stack.Add(absorbed.Owner);
                                _pieces.Remove(absorbed);

                                int stackLevel = zone.Stack.Count - 1;
                                absorbed.Instance.transform.position = (Vector3)cell.Center + Vector3.up * (stackLevel * 0.15f) + Vector3.back * (0.15f + stackLevel * 0.02f);
                                var sr = absorbed.Instance.GetComponent<SpriteRenderer>();
                                if (sr != null) sr.sortingOrder = 10 + stackLevel;

                                PlayBeep(260f + stackLevel * 70f, 0.12f);

                                if (zone.Stack.Count >= maxTowerHeight)
                                {
                                    zone.IsLocked = true;
                                    sealedCellIds.Add(zone.CellId);
                                    if (_zoneVisuals.TryGetValue(zone.Id, out var zSr)) zSr.color = sealedZoneColor;

                                    Transform crown = absorbed.Instance.transform.Find("SealCrown");
                                    if (crown != null) crown.gameObject.SetActive(true);
                                    PlayBeep(660f, 0.25f);
                                }
                            }
                            if (unit.Pieces.Count == 0) unit.Steps = 0;
                        }
                    }
                }
            }
        }

        // Regula actualizată de spawn: 100% garantat când jucătorul activ are <= 2 piese proprii!
        HandlePostStrikeSpawn(CurrentPlayer, side.Id, strikeType);
        OnGameStateChanged?.Invoke();

        var sealedTowers = _zones.Where(z => z.IsLocked).ToList();
        if (sealedTowers.Count >= 3)
        {
            IsGameOver = true;
            IsAnimating = false;
            int wScore = sealedTowers.Count(t => t.Stack.Last() == PlayerOwner.White);
            int bScore = sealedTowers.Count(t => t.Stack.Last() == PlayerOwner.Black);
            PlayerOwner winner = wScore > bScore ? PlayerOwner.White : PlayerOwner.Black;
            OnGameStateChanged?.Invoke();
            OnGameEnded?.Invoke(winner, wScore, bScore);
            yield break;
        }

        CurrentPlayer = CurrentPlayer == PlayerOwner.White ? PlayerOwner.Black : PlayerOwner.White;
        TurnNumber++;
        IsAnimating = false;
        OnGameStateChanged?.Invoke();

        if (vsAI && CurrentPlayer == PlayerOwner.Black && !IsGameOver)
        {
            yield return new WaitForSeconds(0.45f);
            RunBotTurn();
        }
    }

    private void HandlePostStrikeSpawn(PlayerOwner owner, int struckSideId, StrikeType strikeType)
    {
        int totalCount = _pieces.Count;
        int myPiecesCount = _pieces.Count(p => p.Owner == owner);

        // 1. Dacă jucătorul activ mai are 0, 1 sau 2 piese proprii -> 100% SPAWN GARANTAT (inclusiv cu Bara |)
        if (myPiecesCount <= guaranteedSpawnUpToPieces)
        {
            // Permitem depășirea ușoară a plafonului (până la maxFreePieces + 1) doar dacă jucătorul are 0 piese,
            // ca să nu rămână niciodată blocat fără piese pe tablă.
            int allowedCap = myPiecesCount == 0 ? maxFreePieces + 1 : maxFreePieces;
            if (totalCount < allowedCap)
            {
                bool closeToCenter = (strikeType == StrikeType.Bar);
                SpawnInOppositeTrapezoids(owner, struckSideId, closeToCenter);
            }
            return;
        }

        // 2. Dacă jucătorul are deja >= 3 piese proprii -> respectăm plafonul maxim și procentajele 70% / 15%
        if (totalCount >= maxFreePieces) return;

        bool shouldSpawn = strikeType == StrikeType.Fork
            ? UnityEngine.Random.value < forkSpawnChance
            : UnityEngine.Random.value < barSpawnChance;

        if (!shouldSpawn) return;

        SpawnInOppositeTrapezoids(owner, struckSideId, strikeType == StrikeType.Bar);
    }

    private void SpawnInOppositeTrapezoids(PlayerOwner owner, int struckSideId, bool closeToCenter)
    {
        var oppositeSectors = new HashSet<int>
        {
            (struckSideId + 2) % 6,
            (struckSideId + 3) % 6,
            (struckSideId + 4) % 6
        };

        var occupied = new HashSet<int>(_pieces.Select(p => p.CellId).Concat(_zones.Select(z => z.CellId)));

        var oppositeCells = _grid
            .Where(c => oppositeSectors.Contains(c.SectorId) && !occupied.Contains(c.Id))
            .ToList();

        if (oppositeCells.Count == 0) return;

        var filtered = closeToCenter
            ? oppositeCells.Where(c => c.HexDist < 2.65f).ToList()
            : oppositeCells.Where(c => c.HexDist >= 2.35f).ToList();

        var pool = filtered.Count > 0 ? filtered : oppositeCells;
        TriCellData chosen = pool[UnityEngine.Random.Range(0, pool.Count)];
        CreatePiece(owner, chosen.Id);
    }

    // --- INTELIGENȚĂ ARTIFICIALĂ ÎMBUNĂTĂȚITĂ (FĂRĂ BUCLE PE BARĂ) ---
    private void RunBotTurn()
    {
        if (IsGameOver || IsAnimating || CurrentPlayer != PlayerOwner.Black) return;

        var botSides = _sides.Where(s => s.Owner == PlayerOwner.Black).ToList();
        int bestSide = botSides[0].Id;
        StrikeType bestType = StrikeType.Fork;
        float bestScore = float.MinValue;

        foreach (var side in botSides)
        {
            foreach (StrikeType type in new[] { StrikeType.Bar, StrikeType.Fork })
            {
                float sum = 0f;
                for (int i = 0; i < 8; i++)
                {
                    sum += EvaluateMove(side.Id, type);
                }
                // Zgomot mic pentru a evita blocarea repetitivă pe aceeași latură când scorurile sunt apropiate
                float avgScore = (sum / 8f) + UnityEngine.Random.Range(-2.0f, 2.0f);

                if (avgScore > bestScore)
                {
                    bestScore = avgScore;
                    bestSide = side.Id;
                    bestType = type;
                }
            }
        }

        TryExecuteStrike(bestSide, bestType);
    }

    private float EvaluateMove(int sideId, StrikeType strikeType)
    {
        int baseDir = _sides[sideId].DirectionIndex;
        var sealedIds = new HashSet<int>(_zones.Where(z => z.IsLocked).Select(z => z.CellId));
        var simStacks = _zones.Select(z => new List<PlayerOwner>(z.Stack)).ToList();
        var openZones = _zones.Where(z => !z.IsLocked).ToList();

        float score = 0f;
        int blackPiecesMoved = 0;
        int blackPiecesCount = _pieces.Count(p => p.Owner == PlayerOwner.Black);

        // Încurajează Furca (Ψ) când Botul vrea mai multe piese pe tablă sau când piesele sunt blocate
        if (strikeType == StrikeType.Fork)
        {
            if (blackPiecesCount <= 2) score += 18f;
            else if (_pieces.Count < maxFreePieces) score += 10f;
        }

        foreach (var p in _pieces)
        {
            int dir = baseDir;
            if (strikeType == StrikeType.Fork && UnityEngine.Random.value < forkDispersionChance)
            {
                dir = (baseDir + (UnityEngine.Random.value < 0.5f ? 1 : 5)) % 6;
            }

            int steps = strikeType == StrikeType.Bar ? 2 : 3;
            int startCell = p.CellId;
            int curr = startCell;
            Vector2 startPt = _grid[curr].Center;
            bool absorbedThisMove = false;

            for (int s = 1; s <= steps; s++)
            {
                int next = HexGridMath.ComputeSingleStepIntuitive(_grid, curr, dir, startPt, sealedIds);
                if (next == curr) break;
                curr = next;

                int zIdx = _grid[curr].AbsorbingZoneId;
                if (zIdx != -1 && !_zones[zIdx].IsLocked && simStacks[zIdx].Count < maxTowerHeight)
                {
                    simStacks[zIdx].Add(p.Owner);
                    bool isTowerSealed = simStacks[zIdx].Count >= maxTowerHeight;
                    score += p.Owner == PlayerOwner.Black
                        ? (isTowerSealed ? 140f : 45f)
                        : (isTowerSealed ? -120f : -30f);
                    absorbedThisMove = true;
                    if (p.Owner == PlayerOwner.Black) blackPiecesMoved++;
                    break;
                }
            }

            if (!absorbedThisMove && p.Owner == PlayerOwner.Black)
            {
                if (curr != startCell)
                {
                    blackPiecesMoved++;
                    score += 4f; // Recompensă pentru mișcare activă
                }

                // Bonus pentru apropierea de cel mai apropiat turn absorbant deschis
                if (openZones.Count > 0)
                {
                    Vector2 pos = _grid[curr].Center;
                    float minDist = openZones.Min(z => Vector2.Distance(pos, _grid[z.CellId].Center));
                    score += Mathf.Max(0f, 6f - minDist) * 3.5f;
                }
            }
        }

        // Penalizare puternică dacă Botul are piese pe tablă, dar mutarea aleasă nu mișcă nicio piesă neagră (previne buclele!)
        if (blackPiecesCount > 0 && blackPiecesMoved == 0)
        {
            score -= 22f;
        }

        return score;
    }

    // Generează automat un sprite circular cu inel luminos pentru Zonele Absorbante
    private Sprite CreateCircleRingSprite(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float center = size * 0.5f;
        float maxR = center - 2f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                if (dist > maxR)
                {
                    tex.SetPixel(x, y, Color.clear);
                }
                else if (dist > maxR * 0.76f)
                {
                    // Inel exterior intens
                    tex.SetPixel(x, y, Color.white);
                }
                else
                {
                    // Interior semi-transparent
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0.35f));
                }
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private void PlayBeep(float freq, float duration)
    {
        int sampleRate = 22050;
        int samples = Mathf.CeilToInt(sampleRate * duration);
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float env = 1f - (float)i / samples;
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * i / sampleRate) * env * 0.2f;
        }
        AudioClip clip = AudioClip.Create("Tone", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        _audioSource.PlayOneShot(clip);
    }
}