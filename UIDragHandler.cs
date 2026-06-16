using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Gere o arrasto de painéis de UI no ecrã, permite associar um botão de fecho
/// e disponibiliza um atalho de teclado para abrir/fechar a janela.
/// </summary>
public class UIDragHandler : MonoBehaviour, IDragHandler, IPointerDownHandler
{
    [Header("Janela Principal a ser Movida")]
    [Tooltip("Arraste o objeto raiz (Root) da janela para aqui.")]
    public RectTransform windowToMove;

    [Header("Botão de Fecho (Opcional)")]
    [Tooltip("Arraste o botão 'X' correspondente a esta janela para a fechar automaticamente.")]
    public Button closeButton;

    [Header("Atalho de Teclado (Opcional)")]
    [Tooltip("Tecla de atalho no teclado para abrir/fechar (Toggle) esta janela.")]
    public KeyCode toggleKey = KeyCode.None;

    private Canvas canvas;
    private CanvasGroup canvasGroup;

    void Start()
    {
        // Encontra o Canvas principal onde a UI está inserida
        canvas = GetComponentInParent<Canvas>();
        
        // Se não definiste a janela no Inspector, assume que é o objeto pai direto
        if (windowToMove == null)
        {
            windowToMove = transform.parent as RectTransform;
        }

        if (windowToMove != null)
        {
            // Para permitir que a tecla de atalho funcione mesmo com a janela fechada/invisível,
            // utilizamos a técnica profissional do Unity de gerir a visibilidade via CanvasGroup.
            // Isto evita desativar o GameObject (o que mataria a escuta de inputs no Update).
            canvasGroup = windowToMove.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = windowToMove.gameObject.AddComponent<CanvasGroup>();
            }
        }

        // Se um botão de fecho foi associado, subscreve o evento de clique dinamicamente
        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseWindow);
        }

        // Alerta o programador caso tenha colocado uma tecla inválida (não alfabética)
        if (toggleKey != KeyCode.None && !(toggleKey >= KeyCode.A && toggleKey <= KeyCode.Z))
        {
            Debug.LogWarning($"[UIDragHandler] A tecla de atalho '{toggleKey}' em '{gameObject.name}' foi ignorada. Apenas são permitidas letras do alfabeto (A-Z).");
        }
    }

    void Update()
    {
        // Apenas escuta o teclado se a tecla de atalho configurada for uma letra do alfabeto (A-Z)
        if (toggleKey >= KeyCode.A && toggleKey <= KeyCode.Z)
        {
            if (Input.GetKeyDown(toggleKey) && !IsInputFieldFocused())
            {
                ToggleWindow();
            }
        }
    }

    private bool IsInputFieldFocused()
    {
        if (EventSystem.current == null) return false;
        GameObject selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        
        return selected.GetComponent<TMPro.TMP_InputField>() != null || selected.GetComponent<InputField>() != null;
    }

    // Chamado automaticamente quando clicas na barra/header da janela
    public void OnPointerDown(PointerEventData eventData)
    {
        if (windowToMove != null)
        {
            // Move a janela para a frente de todas as outras no Canvas ao clicar
            windowToMove.SetAsLastSibling();
        }
    }

    // Chamado automaticamente quando arrastas a barra com o rato
    public void OnDrag(PointerEventData eventData)
    {
        if (windowToMove != null && canvas != null)
        {
            // Move a janela de acordo com o arrasto do rato no Canvas
            windowToMove.anchoredPosition += eventData.delta / canvas.scaleFactor;
        }
    }

    /// <summary>
    /// Fecha/Oculta a janela utilizando CanvasGroup para manter o script ativo para atalhos.
    /// </summary>
    public void CloseWindow()
    {
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }
        else if (windowToMove != null)
        {
            windowToMove.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Abre/Exibe a janela.
    /// </summary>
    public void OpenWindow()
    {
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = true;
            windowToMove.SetAsLastSibling();
        }
        else if (windowToMove != null)
        {
            windowToMove.gameObject.SetActive(true);
            windowToMove.SetAsLastSibling();
        }
    }

    /// <summary>
    /// Alterna o estado de visibilidade da janela.
    /// </summary>
    public void ToggleWindow()
    {
        if (canvasGroup != null)
        {
            bool wasActive = canvasGroup.alpha > 0.5f;
            if (wasActive) CloseWindow();
            else OpenWindow();
        }
        else if (windowToMove != null)
        {
            bool isCurrentlyActive = windowToMove.gameObject.activeSelf;
            windowToMove.gameObject.SetActive(!isCurrentlyActive);
            if (!isCurrentlyActive)
            {
                windowToMove.SetAsLastSibling();
            }
        }
    }

    /// <summary>
    /// Indica se a janela está atualmente visível/aberta para o utilizador.
    /// </summary>
    public bool IsOpen
    {
        get
        {
            if (canvasGroup != null)
            {
                return canvasGroup.alpha > 0.5f;
            }
            if (windowToMove != null)
            {
                return windowToMove.gameObject.activeSelf;
            }
            return gameObject.activeSelf;
        }
    }
}