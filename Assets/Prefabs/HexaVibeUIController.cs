using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HexaVibeUIController : MonoBehaviour
{
    [Header("Texte HUD")]
    public TMP_Text turnPlayerText;
    public TMP_Text timerAndTurnText;
    public TMP_Text freePiecesText;
    public TMP_Text towersStatusText;

    [Header("Panou Victorie")]
    public GameObject victoryPanel;
    public TMP_Text winnerTitleText;
    public TMP_Text finalStatsText;
    public Button restartButton;
    public Button toggleModeButton;
    public TMP_Text toggleModeLabel;

    private void Start()
    {
        var gm = HexaVibeGameManager.Instance;
        if (gm == null) return;

        gm.OnGameStateChanged += RefreshUI;
        gm.OnGameEnded += HandleGameEnded;

        if (restartButton != null)
            restartButton.onClick.AddListener(() =>
            {
                if (victoryPanel != null) victoryPanel.SetActive(false);
                gm.StartNewGame();
            });

        if (toggleModeButton != null)
            toggleModeButton.onClick.AddListener(() =>
            {
                gm.vsAI = !gm.vsAI;
                if (toggleModeLabel != null)
                    toggleModeLabel.text = gm.vsAI ? "Mod: 1J vs Bot AI" : "Mod: 2 Jucători Local";
                if (victoryPanel != null) victoryPanel.SetActive(false);
                gm.StartNewGame();
            });

        if (victoryPanel != null) victoryPanel.SetActive(false);
        RefreshUI();
    }

    private void Update()
    {
        var gm = HexaVibeGameManager.Instance;
        if (gm != null && !gm.IsGameOver && timerAndTurnText != null)
        {
            int min = Mathf.FloorToInt(gm.ElapsedTime / 60f);
            int sec = Mathf.FloorToInt(gm.ElapsedTime % 60f);
            timerAndTurnText.text = $"Timp: {min:00}:{sec:00} | Tura: {gm.TurnNumber}";
        }
    }

    private void RefreshUI()
    {
        var gm = HexaVibeGameManager.Instance;
        if (gm == null) return;

        if (turnPlayerText != null)
        {
            turnPlayerText.text = gm.CurrentPlayer == PlayerOwner.White
                ? "Rândul Jucătorului 1 (ALB)"
                : (gm.vsAI ? "Bot AI (NEGRU) mută..." : "Rândul Jucătorului 2 (NEGRU)");
        }

        if (freePiecesText != null)
        {
            freePiecesText.text = $"Piese libere: {gm.FreePiecesCount} (Prag spawn: {gm.guaranteedSpawnUpToPieces}–{gm.maxFreePieces})";
        }

        if (towersStatusText != null && gm.Zones != null)
        {
            int sealedCount = gm.Zones.Count(z => z.IsLocked);
            string details = string.Join(" | ", gm.Zones.Select(z =>
            {
                string top = z.Stack.Count > 0 ? (z.Stack.Last() == PlayerOwner.White ? "ALB" : "NEGRU") : "-";
                return $"{z.Name}: {z.Stack.Count}/{gm.maxTowerHeight} ({top})";
            }));
            towersStatusText.text = $"Turnuri sigilate: {sealedCount}/3\n{details}";
        }
    }

    private void HandleGameEnded(PlayerOwner winner, int wScore, int bScore)
    {
        if (victoryPanel != null) victoryPanel.SetActive(true);
        if (winnerTitleText != null)
        {
            winnerTitleText.text = winner == PlayerOwner.White
                ? "Jucătorul 1 (ALB) Câștigă!"
                : "Jucătorul 2 / Bot (NEGRU) Câștigă!";
        }
        if (finalStatsText != null)
        {
            finalStatsText.text = $"Scor Turnuri Sigilate: {wScore} - {bScore}";
        }
    }
}