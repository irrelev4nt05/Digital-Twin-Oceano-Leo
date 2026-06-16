using UnityEngine;

/// <summary>
/// Controlador genérico e modular para janelas de UI.
/// Permite abrir, fechar ou alternar a visibilidade de painéis de forma simples.
/// </summary>
public class UIWindowController : MonoBehaviour
{
    [Header("Configuração da Janela")]
    [Tooltip("O GameObject da janela a ser controlada. Se deixado em branco, assume o próprio objeto onde o script está anexado.")]
    public GameObject windowGameObject;

    void Start()
    {
        // Fallback para o próprio objeto se não estiver atribuído no Inspector
        if (windowGameObject == null)
        {
            windowGameObject = this.gameObject;
        }
    }

    /// <summary>
    /// Fecha/Oculta a janela (desativa o GameObject).
    /// </summary>
    public void CloseWindow()
    {
        if (windowGameObject != null)
        {
            windowGameObject.SetActive(false);
        }
    }

    /// <summary>
    /// Abre/Exibe a janela (ativa o GameObject).
    /// </summary>
    public void OpenWindow()
    {
        if (windowGameObject != null)
        {
            windowGameObject.SetActive(true);
        }
    }

    /// <summary>
    /// Alterna o estado de visibilidade da janela (abre se oculta, fecha se visível).
    /// </summary>
    public void ToggleWindow()
    {
        if (windowGameObject != null)
        {
            windowGameObject.SetActive(!windowGameObject.activeSelf);
        }
    }
}
