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

    // Burbujas que suelta el buzo al respirar (partículas baratas; apagadas en el perfil Bajo)
    ParticleSystem burbujas;
    float tSoplido = 1f;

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

        if (cabezaBajo) SoltarBurbujas(p, agua, dt);
        else tSoplido = 0.6f;   // al zambullirte, el primer soplido sale enseguida

        // F junto a un cofre en el fondo
        if (p.Buceando && Teclas.Pulsada(Accion.Usar))
        {
            Pecios.Pecio c = CofreCercano(p.transform.position);
            if (c != null) Abrir(c, p);
        }
    }

    // ---------- Burbujas ----------
    // Cada par de segundos el buzo suelta un soplido de burbujas que sube hacia la superficie.
    // Sin aire salen más seguido y más grandes (te estás ahogando). Viven solo hasta llegar arriba.
    void SoltarBurbujas(Personaje p, float agua, float dt)
    {
        if (PerfilGrafico.Actual == PerfilGrafico.Nivel.Bajo) return;
        tSoplido -= dt;
        if (tSoplido > 0f) return;
        tSoplido = SinAire ? Random.Range(0.35f, 0.6f) : Random.Range(1.8f, 3f);
        if (burbujas == null) CrearBurbujas();
        if (burbujas == null) return;

        Vector3 boca = p.transform.position + Vector3.up * 1.55f + p.transform.forward * 0.2f;
        float hondo = agua - boca.y;
        if (hondo < 0.3f) return;
        const float subida = 1.4f;   // m/s
        int n = Mathf.Max(2, Mathf.RoundToInt((SinAire ? 9 : 5) * PerfilGrafico.Ahora.particulas));
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            float vel = subida * Random.Range(0.8f, 1.25f);
            ep.position = boca + Random.insideUnitSphere * 0.08f;
            ep.velocity = new Vector3(Random.Range(-0.15f, 0.15f), vel, Random.Range(-0.15f, 0.15f));
            ep.startSize = Random.Range(0.04f, SinAire ? 0.16f : 0.11f);
            ep.startLifetime = Mathf.Min(4f, hondo / vel);   // se apaga al llegar a la superficie
            ep.startColor = new Color(0.8f, 0.95f, 1f, Random.Range(0.45f, 0.75f));
            burbujas.Emit(ep, 1);
        }
    }

    void CrearBurbujas()
    {
        var g = new GameObject("Burbujas");
        g.transform.SetParent(transform, false);
        burbujas = g.AddComponent<ParticleSystem>();
        burbujas.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = burbujas.main;
        main.loop = true; main.playOnAwake = false;   // en bucle para que siga simulando lo que se emite
        main.maxParticles = 120; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        var em = burbujas.emission; em.enabled = false;   // solo salen con Emit
        var forma = burbujas.shape; forma.enabled = false;
        var r = g.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Shader sh = Resources.Load<Shader>("Shaders/Lluvia");   // el mismo de la lluvia: transparente, sin luz, color por partícula
        if (sh == null) sh = Shader.Find("Pirata/Lluvia");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null) { Destroy(g); burbujas = null; return; }
        r.sharedMaterial = new Material(sh);
        burbujas.Play();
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
        // En aguas del kraken, a veces el cofre guarda ámbar (botín raro). Se tira al final: el resto del botín no cambia.
        if (Kraken.AguasDelKraken(OrigenFlotante.AMundo(pe.pos)) && r.NextDouble() < 0.35)
        {
            int a = inv.Recibir(Inventario.Ambar, 1 + (r.NextDouble() < 0.3 ? 1 : 0));
            if (a > 0) extra += (extra == "" ? " y" : ",") + " " + a + " ámbar";
        }
        pe.saqueado = true;
        Pecios.Rearmar(pe);
        // Pecio de un rumor: se quita la marca roja que puso el mercader (queda la cruz del pecio en la carta)
        Navegacion nav = Navegacion.Instancia;
        if (pe.rumor && nav != null)
            for (int k = nav.Marcas.Count - 1; k >= 0; k--)
            {
                Vector3 d = nav.Marcas[k].pos - pe.pos; d.y = 0f;
                if (nav.Marcas[k].nombre == "Pecio de " + pe.nombre && d.sqrMagnitude < 20f * 20f) { nav.Marcas.RemoveAt(k); break; }
            }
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
