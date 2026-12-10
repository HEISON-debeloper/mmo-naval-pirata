using UnityEngine;

// Hambre y sed del personaje. Al llegar a 0 empiezas a perder vida.
// En el mar no hay comida: hay que llevarla desde la isla en el inventario.
// Escorbuto del pirata: los cocos y la carne llenan, pero sin fruta durante 3 días del juego (3 horas reales)
// te da escorbuto: la vida no pasa del 70 % hasta que comas una fruta. Al segundo día ya avisa.
[RequireComponent(typeof(Personaje))]
public class Supervivencia : MonoBehaviour
{
    [Tooltip("Minutos para pasar de lleno a muerto de hambre.")]
    public float minutosHambre = 15f;
    [Tooltip("Minutos para pasar de hidratado a muerto de sed.")]
    public float minutosSed = 10f;
    [Tooltip("Vida que pierdes por segundo con hambre o sed en 0.")]
    public float danoPorSegundo = 1f;

    public float Hambre { get; private set; } = 100f;
    public float Sed { get; private set; } = 100f;

    const float SegundosPorHora = 150f;      // un día del juego = 1 hora real (como la tripulación)
    public const float HorasEscorbuto = 72f; // 3 días sin fruta
    public const float VidaConEscorbuto = 0.7f;
    public float HorasSinFruta { get; private set; }   // se guarda con la partida
    public bool Escorbuto => HorasSinFruta >= HorasEscorbuto;
    public bool PideFruta => !Escorbuto && HorasSinFruta >= HorasEscorbuto - 24f;   // 2 días sin fruta: encías sangrando
    bool avisoFruta, avisoEscorbuto;

    Personaje p;
    float acumulado;

    void Awake() => p = GetComponent<Personaje>();

    void Update()
    {
        if (ModoCreativo.Activo) { Hambre = 100f; Sed = 100f; return; }
        if (MenuPrincipal.Visible) return;   // con el menú principal abierto no da hambre ni sed
        float dt = Time.deltaTime;
        Hambre = Mathf.Max(0f, Hambre - 100f / (minutosHambre * 60f) * dt * Pactos.Hambre);   // pactos: Oro Maldito
        Sed = Mathf.Max(0f, Sed - 100f / (minutosSed * 60f) * dt * Pactos.Sed);              // pactos: Sed del Kraken

        HorasSinFruta += dt / SegundosPorHora;
        Fama.PasarHoras(dt / SegundosPorHora);   // la Corona olvida con los días
        if (Escorbuto)
        {
            if (!avisoEscorbuto) { avisoEscorbuto = true; p.Avisar("¡Tienes escorbuto! 3 días sin fruta: la vida no pasa del 70 %. Come una fruta"); }
            float tope = p.vidaMaxima * VidaConEscorbuto;
            if (p.Vida > tope) p.FijarVida(tope);
        }
        else if (HorasSinFruta >= HorasEscorbuto - 24f && !avisoFruta)
        {
            avisoFruta = true;
            p.Avisar("Llevas 2 días sin probar fruta: te sangran las encías. Come una o mañana tendrás escorbuto");
        }

        if (Hambre <= 0f || Sed <= 0f)
        {
            acumulado += danoPorSegundo * dt;
            if (acumulado >= 5f) { p.RecibirDano(acumulado); acumulado = 0f; }
        }
    }

    public void Comer(float hambre, float sed)
    {
        Hambre = Mathf.Min(100f, Hambre + hambre);
        Sed = Mathf.Min(100f, Sed + sed);
    }

    // Comer fruta cura el escorbuto y reinicia la cuenta
    public void ComioFruta()
    {
        if (Escorbuto) Notificaciones.Mostrar("La fruta te cura el escorbuto", Notificaciones.Tipo.Exito, 4f, "fruta");
        HorasSinFruta = 0f; avisoFruta = false; avisoEscorbuto = false;
    }

    // Al cargar la partida (sin avisar otra vez si ya estabas enfermo)
    public void FijarSinFruta(float horas)
    {
        HorasSinFruta = Mathf.Clamp(horas, 0f, 10000f);
        avisoFruta = HorasSinFruta >= HorasEscorbuto - 24f;
        avisoEscorbuto = Escorbuto;
    }

    public void Reiniciar() { Hambre = 100f; Sed = 100f; }
    public void Fijar(float hambre, float sed) { Hambre = Mathf.Clamp(hambre, 0f, 100f); Sed = Mathf.Clamp(sed, 0f, 100f); }
}
