using UnityEngine;

public class HighLight : MonoBehaviour
{
    public Color colorLight = Color.white;
    public float velocity = 3f;

    private Material material;
    private Color colorOriginal;
    private bool looking;

    void Start()
    {
        material = GetComponentInChildren<Renderer>().material;
        material.EnableKeyword("_EMISSION");
        colorOriginal = material.GetColor("_EmissionColor");
    }

    public void TurnOnLight()
    {
        looking = true;
    }

    void LateUpdate()
    {
        if (looking)
        {
            float pulse = Mathf.PingPong(Time.time * velocity, 1f);
            material.SetColor("_EmissionColor", colorLight * pulse);
            looking = false;
        }
        else
        {
            material.SetColor("_EmissionColor", colorOriginal);
        }
    }
}