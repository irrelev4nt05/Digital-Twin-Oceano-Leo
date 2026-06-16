using UnityEngine;

/// <summary>
/// Garante que o objeto (ex: Texto Flutuante) está sempre virado para a câmara,
/// como um "Billboard", para ser legível de qualquer ângulo no espaço 3D.
/// </summary>
public class FaceCamera : MonoBehaviour
{
    private Camera mainCamera;

    void Start()
    {
        mainCamera = Camera.main;
    }

    void LateUpdate()
    {
        if (mainCamera != null)
        {
            // Faz com que o objeto acompanhe a rotação da câmara
            transform.rotation = mainCamera.transform.rotation;
        }
        else
        {
            mainCamera = Camera.main;
        }
    }
}
