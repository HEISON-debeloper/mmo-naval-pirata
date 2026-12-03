using UnityEngine;

// Buceo: mientras nadas, mantén Correr (Shift) para sumergirte; al soltar subes solo y con Saltar (Espacio) subes rápido.
// El aire dura poco: si se acaba, te ahogas poco a poco. Abajo, cada pecio tiene su casco hundido con un cofre
// que se abre una sola vez con F (queda vacío para siempre y se guarda con la partida).
// Bajo el agua la niebla se vuelve verdosa y se oscurece con la profundidad.
[DefaultExecutionOrder(1000)]   // después de CicloDia y Clima, que también tocan la niebla
public class Buceo : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Buceo").AddComponent<Buceo>(); }

    public static Buceo I { get; private set; }

    public const float AireMaximo = 35f;          // segundos bajo el agua
    public const float ProfundidadMaxima = 32f;   // metros
    public const float VelocidadBajar = 2.6f;
    public const float VelocidadSubir = 1.3f;
    const float DanoAhogo = 9f;                   // vida por segundo sin aire
    const float AlcanceCofre = 3.2f;

    public static float Aire { get; private set; } = AireMaximo;
    public static bool SinAire => Aire <= 0f;

    // Niebla de arriba (para devolverla al salir del agua)
    bool bajoAgua;
    Color nieblaColor, fondo;
    float nieblaInicio, nieblaFin;
    bool nieblaActiva;
    FogMode nieblaModo;
    Color colorPuesto;   // el color que pusimos bajo el agua el cuadro anterior
    float tAvisoAire;
    bool avisoPocoAire;   // el aviso de «poco aire» sale una vez por zambullida

    // En el teléfono el aviso de aire también se siente: una vibración corta.
    // En PC no hace nada.
    static void Vibrar()
    {
#if UNITY_ANDROID || UNITY_IOS
        if (Application.isMobilePlatform) Handheld.Vibrate();
#endif
    }

    void Awake() { I = this; }
    void OnDestroy() { if (I == this) { if (bajoAgua) RestaurarNiebla(); I = null; } }

    void Update()
    {
        Personaje p = Personaje.Instancia;
        if (p == null) return;
        float dt = Time.deltaTime;
        float agua = Olas.Altura(p.transform.position);
        bool cabezaBajo = p.Buceando && p.transform.position.y + 1.5f < agua;

        if (cabezaBajo)
        {
            float gasto = Pactos.Tiene("kraken") ? 1.25f : 1f;   // la Sed del Kraken también ahoga antes
            bool teniaAire = Aire > 0f;
            Aire = Mathf.Max(0f, Aire - dt * gasto);
            tAvisoAire -= dt;   // el reloj de avisos corre siempre que estás abajo
            if (Aire <= 0f)
            {
                p.RecibirDano(DanoAhogo * dt);
                // Al quedarte sin aire se avisa en el acto (antes esperaba lo que faltara del aviso de «poco aire»)
                if (teniaAire || tAvisoAire <= 0f)
                {
                    Notificaciones.Mostrar("¡Sin aire! Suelta Shift para subir", Notificaciones.Tipo.Peligro, 2.5f, "alerta");
                    Vibrar();
                    tAvisoAire = 3f;
                }
            }
            else if (Aire < 8f && !avisoPocoAire)
            {
                Notificaciones.Mostrar("Te queda poco aire", Notificaciones.Tipo.Alerta, 2.5f, "alerta");
                Vibrar();
                avisoPocoAire = true;
                tAvisoAire = 6f;
            }
        }
        else
        {
            Aire = Mathf.Min(AireMaximo, Aire + dt * AireMaximo / 3f);   // en 3 s respiras de nuevo
            tAvisoAire = 0f;
            if (Aire >= 8f) avisoPocoAire = false;
        }

        // F junto a un cofre en el fondo
        if (p.Buceando && Teclas.Pulsada(Accion.Usar))
        {
            Pecios.Pecio c = CofreCercano(p.transform.position);
            if (c != null) Abrir(c, p);
        }
    }

    static Pecios.Pecio CofreCercano(Vector3 pos)
    {
        Pecios.Pecio mejor = null;
        float d = AlcanceCofre * AlcanceCofre;
        foreach (Pecios.Pecio pe in Pecios.Todos)
        {
            if (pe.saqueado) continue;
            float dd = (Pecios.PosCofre(pe) - (pos + Vector3.up * 0.9f)).sqrMagnitude;
            if (dd < d) { d = dd; mejor = pe; }
        }
        return mejor;
    }

    // Lo que dice la ayuda de abajo (null si no hay cofre al alcance)
    public static string AyudaCofre()
    {
        Personaje p = Personaje.Instancia;
        if (p == null) return null;
        Pecios.Pecio c = CofreCercano(p.transform.position);
        return c != null ? "abrir el cofre de " + c.nombre : null;
    }

    // El botín del cofre crece con el tamaño del barco hundido
    static void Abrir(Pecios.Pecio pe, Personaje p)
    {
        Inventario inv = p.GetComponent<Inventario>();
        if (inv == null) return;
        float t = Mathf.Clamp(pe.largo / 30f, 0.4f, 2f);
        var r = new System.Random(pe.pos.GetHashCode() ^ 7919);
        int oro = Mathf.RoundToInt((25 + r.Next(0, 40)) * t);
        if (Pactos.Tiene("oro")) oro *= 2;   // Oro Maldito: botín doble
        inv.Recibir(Inventario.Oro, oro);
        string extra = "";
        if (r.NextDouble() < 0.5)
        {
            int n = inv.Recibir(Inventario.Lingote, 1 + r.Next(0, Mathf.CeilToInt(2 * t)));
            if (n > 0) extra = " y " + n + " lingote" + (n > 1 ? "s" : "") + " de hierro";
        }
        if (pe.largo >= 24f && r.NextDouble() < 0.25 && inv.Recibir(Inventario.Canon, 1) > 0) extra += (extra == "" ? " y" : ",") + " un cañón";
        pe.saqueado = true;
        Pecios.Rearmar(pe);
        Notificaciones.Mostrar("Cofre de " + pe.nombre + ": " + oro + " de oro" + extra, Notificaciones.Tipo.Descubrimiento, 4.5f, "caja");
    }

    // ---------- Vista bajo el agua ----------
    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position;
        float agua = Olas.Altura(c);
        bool bajo = c.y < agua - 0.15f;
        if (bajo && !bajoAgua) GuardarNiebla(cam);
        else if (bajo && RenderSettings.fogColor != colorPuesto) GuardarNiebla(cam);   // CicloDia ya puso el cielo de este cuadro: tomar la luz de ahora (atardecer, nubes)
        if (!bajo && bajoAgua) RestaurarNiebla();
        bajoAgua = bajo;
        if (!bajo) return;

        // Verde azulado arriba, casi negro al fondo
        float t = Mathf.Clamp01((agua - c.y) / ProfundidadMaxima);
        float luz = Mathf.Clamp01(nieblaColor.grayscale * 1.4f);   // de noche, el mar también es oscuro
        Color col = Color.Lerp(new Color(0.07f, 0.32f, 0.36f), new Color(0.01f, 0.04f, 0.06f), t) * Mathf.Lerp(0.35f, 1f, luz);
        col.a = 1f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = col;
        RenderSettings.fogStartDistance = 0f;
        RenderSettings.fogEndDistance = Mathf.Lerp(38f, 14f, t);
        cam.backgroundColor = col;
        colorPuesto = col;
    }

    void GuardarNiebla(Camera cam)
    {
        nieblaColor = RenderSettings.fogColor;
        nieblaInicio = RenderSettings.fogStartDistance;
        nieblaFin = RenderSettings.fogEndDistance;
        nieblaActiva = RenderSettings.fog;
        nieblaModo = RenderSettings.fogMode;
        fondo = cam.backgroundColor;
    }

    void RestaurarNiebla()
    {
        RenderSettings.fog = nieblaActiva;
        RenderSettings.fogMode = nieblaModo;
        RenderSettings.fogColor = nieblaColor;
        RenderSettings.fogStartDistance = nieblaInicio;
        RenderSettings.fogEndDistance = nieblaFin;
        Camera cam = Camera.main;
        if (cam != null) cam.backgroundColor = fondo;
        bajoAgua = false;
    }
}
