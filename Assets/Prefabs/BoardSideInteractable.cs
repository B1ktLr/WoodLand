using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

[RequireComponent(typeof(Collider2D))]
public class BoardSideInteractable : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    private HexSideData _sideData;
    private SpriteRenderer _sr;
    private Vector3 _baseLocalPos;
    private bool _isHovered;

    public void Initialize(HexSideData sideData)
    {
        _sideData = sideData;
        _sr = GetComponent<SpriteRenderer>();
        _baseLocalPos = transform.localPosition;
    }

    private void Update()
    {
        if (_sr == null || _sideData == null || HexaVibeGameManager.Instance == null) return;

        var gm = HexaVibeGameManager.Instance;
        bool canInteract = gm.CurrentPlayer == _sideData.Owner
                           && !gm.IsAnimating
                           && !gm.IsGameOver
                           && !(gm.vsAI && gm.CurrentPlayer == PlayerOwner.Black);

        if (!canInteract)
        {
            _sr.color = new Color(0.55f, 0.60f, 0.70f, 0.22f);
            transform.localScale = new Vector3(2.8f, 0.18f, 1f);
            return;
        }

        transform.localScale = _isHovered
            ? new Vector3(2.92f, 0.28f, 1f)
            : new Vector3(2.8f, 0.22f, 1f);

        if (_sideData.Owner == PlayerOwner.White)
            _sr.color = _isHovered ? new Color(0.98f, 0.75f, 0.14f) : Color.white;
        else
            _sr.color = _isHovered ? new Color(0.13f, 0.83f, 0.93f) : new Color(0.22f, 0.74f, 0.97f);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (HexaVibeGameManager.Instance == null) return;

        if (eventData.button == PointerEventData.InputButton.Left)
        {
            HexaVibeGameManager.Instance.TryExecuteStrike(_sideData.Id, StrikeType.Bar);
        }
        else if (eventData.button == PointerEventData.InputButton.Right)
        {
            HexaVibeGameManager.Instance.TryExecuteStrike(_sideData.Id, StrikeType.Fork);
        }
    }

    public void OnPointerEnter(PointerEventData eventData) => _isHovered = true;
    public void OnPointerExit(PointerEventData eventData) => _isHovered = false;

    public void PlayStrikePunch()
    {
        StopAllCoroutines();
        StartCoroutine(PunchRoutine());
    }

    private IEnumerator PunchRoutine()
    {
        Vector2 dir = HexGridMath.Directions[_sideData.DirectionIndex];
        Vector3 inwardOffset = (Vector3)(dir * 0.18f);
        float t = 0f;
        while (t < 0.18f)
        {
            t += Time.deltaTime;
            float wave = Mathf.Sin((t / 0.18f) * Mathf.PI);
            transform.localPosition = _baseLocalPos + inwardOffset * wave;
            yield return null;
        }
        transform.localPosition = _baseLocalPos;
    }
}
