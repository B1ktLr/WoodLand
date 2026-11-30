using System.Collections.Generic;
using UnityEngine;

public enum PlayerOwner { White, Black }
public enum StrikeType { Bar, Fork } // Bar = Click Stânga (|), Fork = Click Dreapta (Ψ)

public class TriCellData
{
    public int Id;
    public string Key;
    public int U;
    public int V;
    public bool IsUp;
    public float HexDist;
    public int SectorId; // 0..5 (cele 6 sectoare trapezoidale ale inelului)
    public Vector2 Center;
    public List<NeighborLink> Neighbors = new List<NeighborLink>();
    public int AbsorbingZoneId = -1;
}

public struct NeighborLink
{
    public int CellId;
    public Vector2 NormalDir;
}

public class AbsorbingZoneData
{
    public int Id;
    public string Name;
    public int CellId;
    public List<PlayerOwner> Stack = new List<PlayerOwner>();
    public bool IsLocked;
}

public class HexSideData
{
    public int Id;
    public string Label;
    public PlayerOwner Owner;
    public int DirectionIndex;
    public Vector2 V1;
    public Vector2 V2;
}

public static class HexGridMath
{
    public static readonly float Sqrt3 = Mathf.Sqrt(3f);

    // Cele 6 direcții de propagare a impulsului (în coordonate Unity, Y pozitiv în sus)
    public static readonly Vector2[] Directions = new Vector2[]
    {
        new Vector2(0f, -1f),                 // 0: Jos (lovitură de pe latura SUS)
        new Vector2(-Sqrt3 * 0.5f, -0.5f),    // 1: Stânga-Jos (lovitură DREAPTA-SUS)
        new Vector2(-Sqrt3 * 0.5f,  0.5f),    // 2: Stânga-Sus (lovitură DREAPTA-JOS)
        new Vector2(0f,  1f),                 // 3: Sus (lovitură de pe latura JOS)
        new Vector2( Sqrt3 * 0.5f,  0.5f),    // 4: Dreapta-Sus (lovitură STÂNGA-JOS)
        new Vector2( Sqrt3 * 0.5f, -0.5f)     // 5: Dreapta-Jos (lovitură STÂNGA-SUS)
    };

    public static Vector2 ObliqueToUnity(float u, float v)
    {
        return new Vector2(u + 0.5f * v, (Sqrt3 * 0.5f) * v);
    }

    // Împarte inelul în cele 6 sectoare trapezoidale corespunzătoare celor 6 laturi
    public static int GetTrapezoidSectorId(float cu, float cv)
    {
        Vector2 pos = ObliqueToUnity(cu, cv);
        float deg = Mathf.Atan2(pos.y, pos.x) * Mathf.Rad2Deg;
        if (deg < 0f) deg += 360f;

        if (deg >= 60f && deg < 120f) return 0;   // Sus
        if (deg >= 0f && deg < 60f) return 1;     // Dreapta-Sus
        if (deg >= 300f && deg < 360f) return 2;  // Dreapta-Jos
        if (deg >= 240f && deg < 300f) return 3;  // Jos
        if (deg >= 180f && deg < 240f) return 4;  // Stânga-Jos
        return 5;                                 // Stânga-Sus [120, 180)
    }

    public static List<HexSideData> BuildHexSides()
    {
        return new List<HexSideData>
        {
            new HexSideData { Id = 0, Label = "Sus",         Owner = PlayerOwner.White, DirectionIndex = 0, V1 = ObliqueToUnity(-4, 4),  V2 = ObliqueToUnity(0, 4) },
            new HexSideData { Id = 1, Label = "Dreapta-Sus", Owner = PlayerOwner.Black, DirectionIndex = 1, V1 = ObliqueToUnity(0, 4),   V2 = ObliqueToUnity(4, 0) },
            new HexSideData { Id = 2, Label = "Dreapta-Jos", Owner = PlayerOwner.White, DirectionIndex = 2, V1 = ObliqueToUnity(4, 0),   V2 = ObliqueToUnity(4, -4) },
            new HexSideData { Id = 3, Label = "Jos",         Owner = PlayerOwner.Black, DirectionIndex = 3, V1 = ObliqueToUnity(4, -4),  V2 = ObliqueToUnity(0, -4) },
            new HexSideData { Id = 4, Label = "Stânga-Jos",  Owner = PlayerOwner.White, DirectionIndex = 4, V1 = ObliqueToUnity(0, -4),  V2 = ObliqueToUnity(-4, 0) },
            new HexSideData { Id = 5, Label = "Stânga-Sus",  Owner = PlayerOwner.Black, DirectionIndex = 5, V1 = ObliqueToUnity(-4, 0),  V2 = ObliqueToUnity(-4, 4) }
        };
    }

    public static List<TriCellData> BuildTriangularRing()
    {
        var cells = new List<TriCellData>();
        var map = new Dictionary<string, TriCellData>();

        for (int u = -5; u <= 5; u++)
        {
            for (int v = -5; v <= 5; v++)
            {
                TryAddCell(cells, map, u, v, true);
                TryAddCell(cells, map, u, v, false);
            }
        }

        // Conectarea celulelor adiacente muchie-la-muchie
        foreach (var cell in cells)
        {
            string[] candidates = cell.IsUp
                ? new[] { $"{cell.U},{cell.V - 1},D", $"{cell.U},{cell.V},D", $"{cell.U - 1},{cell.V},D" }
                : new[] { $"{cell.U},{cell.V + 1},U", $"{cell.U},{cell.V},U", $"{cell.U + 1},{cell.V},U" };

            foreach (string key in candidates)
            {
                if (map.TryGetValue(key, out TriCellData neighbor))
                {
                    Vector2 dir = (neighbor.Center - cell.Center).normalized;
                    cell.Neighbors.Add(new NeighborLink { CellId = neighbor.Id, NormalDir = dir });
                }
            }
        }

        return cells;
    }

    private static void TryAddCell(List<TriCellData> cells, Dictionary<string, TriCellData> map, int u, int v, bool isUp)
    {
        float offset = isUp ? (1f / 3f) : (2f / 3f);
        float cu = u + offset;
        float cv = v + offset;
        float hexDist = Mathf.Max(Mathf.Abs(cu), Mathf.Abs(cv), Mathf.Abs(cu + cv));

        if (hexDist < 4f && hexDist > 2f)
        {
            string key = $"{u},{v},{(isUp ? "U" : "D")}";
            var cell = new TriCellData
            {
                Id = cells.Count,
                Key = key,
                U = u,
                V = v,
                IsUp = isUp,
                HexDist = hexDist,
                SectorId = GetTrapezoidSectorId(cu, cv),
                Center = ObliqueToUnity(cu, cv)
            };
            cells.Add(cell);
            map[key] = cell;
        }
    }

    // Mișcare intuitivă pe culoar liniar: piesa merge drept pe direcția impulsului
    // și glisează lin dacă atinge oblic hexagonul interior gol (fără ricoșeuri haotice).
    public static int ComputeSingleStepIntuitive(
        List<TriCellData> grid,
        int currentCellId,
        int dirIndex,
        Vector2 startPoint,
        HashSet<int> sealedCellIds)
    {
        TriCellData cell = grid[currentCellId];
        Vector2 dir = Directions[dirIndex];

        int bestCellId = currentCellId;
        float bestRayDist = float.MaxValue;

        foreach (var neighbor in cell.Neighbors)
        {
            if (sealedCellIds.Contains(neighbor.CellId)) continue;

            float dot = Vector2.Dot(neighbor.NormalDir, dir);
            if (dot <= 0.10f) continue; // Ignoră direcțiile înapoi

            if (dot > 0.90f)
            {
                return neighbor.CellId;
            }

            Vector2 nCenter = grid[neighbor.CellId].Center;
            float rayDist = Mathf.Abs((nCenter.x - startPoint.x) * dir.y - (nCenter.y - startPoint.y) * dir.x);

            if (rayDist < bestRayDist)
            {
                bestRayDist = rayDist;
                bestCellId = neighbor.CellId;
            }
        }

        return bestCellId;
    }
}
