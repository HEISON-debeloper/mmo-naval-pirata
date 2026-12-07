using UnityEngine;

// Tiburones: si buceas en aguas hondas (lejos del fondo), al rato puede llegar un tiburón.
// Primero da vueltas a tu alrededor, cada vez más cerca; luego embiste. Si te alcanza, muerde (te quita vida)
// y se aleja un rato antes de volver. Si sales del agua, se va.
// Se puede espantar con un golpe en el hocico (clic o botón de espada cuando está cerca), y si tienes poca vida
// huele la sangre: llega antes y se acerca más rápido. Si buceas cerca de la superficie, al rondar asoma la aleta.
// Con varios golpes en el hocico (3) se rinde, se va para no volver en un buen rato y deja carne (comida).
// Cada mordida deja una nube de sangre en el agua (partículas baratas; apagadas en el perfil Bajo).
// Es uno solo y muy barato (una malla simple), así que existe en todos los perfiles gráficos, Android incluido.
public class Tiburones : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Tiburones").AddComponent<Tiburones>(); }

    public static Tiburones I { get; private set; }

    const float EsperaMinima = 10f;     // segundos bajo el agua antes de que pueda aparecer
    const float FondoHondo = 14f;       // si el fondo está más cerca que esto bajo tus pies, no vienen
    const float RadioInicial = 22f;     // aparece lejos, entre la bruma
    const float RadioFinal = 7f;        // y va cerrando el círculo
    const float Mordida = 18f;          // vida que quita cada mordida (el pirata tiene 100)
    const float TiempoFuera = 4f;       // segundos fuera del agua antes de que se vaya
    const float AlcanceGolpe = 3.2f;    // a esta distancia del pecho se le puede dar un golpe
    const float VidaSangre = 0.35f;     // con menos de esta parte de la vida, huele la sangre
    const int GolpesRendirse = 3;       // golpes en el hocico para que se rinda
    const int CarneQueDeja = 2;         // trozos de carne que deja al rendirse
    const float DistanciaBodega = 40f;  // si la mochila está llena, la carne va a la bodega de tu barco si está a menos de esto

    enum Fase { Rondar, Embestir, Alejarse }

    Transform tiburon;
    Fase fase;
    int golpesRecibidos;   // golpes en el hocico que lleva este tiburón
    float angulo, radio, tFase, tAbajo, tFuera, tChequeo, sentido = 1f;
    float tSuelo, sueloY = float.NegativeInfinity, tGiro;   // fondo bajo el destino (se mira 4 veces por segundo)
    static readonly RaycastHit[] golpes = new RaycastHit[8];
    Vector3 antes;
    static Mesh malla;
    static Material material;
    ParticleSystem sangre;   // nube roja que deja la mordida (se crea la primera vez que muerde)

    void Awake() { I = this; OrigenFlotante.AlMover += Correr; }
    void OnDestroy() { if (I == this) I = null; OrigenFlotante.AlMover -= Correr; Quitar(); }
    // El tiburón se corre solo (es del mundo); su última posición hay que correrla a mano para que no gire de golpe
    void Correr(Vector3 c) { antes -= c; tSuelo = 0f; }

    public bool Activo => tiburon != null;

    void Update()
    {
        Personaje p = Personaje.Instancia;
        float dt = Time.deltaTime;
        bool abajo = p != null && p.Buceando && p.transform.position.y + 1.5f < Olas.Altura(p.transform.position);
        if (!abajo)
        {
            tAbajo = 0f;
            tFuera += dt;
            if (tFuera > TiempoFuera && tiburon != null) Quitar();
            return;
        }
        tFuera = 0f;
        tAbajo += dt;
        Vector3 yo = p.transform.position;

        if (tiburon == null)
        {
            // Cada pocos segundos se mira si llega uno: solo en aguas hondas y tras un rato abajo
            tChequeo -= dt;
            bool sangre = Sangra(p);
            if (tAbajo < (sangre ? EsperaMinima * 0.4f : EsperaMinima) || tChequeo > 0f) return;
            tChequeo = 3f;
            if (Random.value > (sangre ? 0.7f : 0.35f) || !AguaHonda(yo)) return;
            Aparecer(yo, sangre, p.transform);
            return;
        }
        Mover(p, yo, dt);
    }

    static bool Sangra(Personaje p) => p.Vida < p.vidaMaxima * VidaSangre;

    // Golpe en el hocico: si el tiburón está cerca, se espanta y tarda en volver. Devuelve si le dio.
    public bool Espantar(Vector3 yo)
    {
        if (tiburon == null || fase == Fase.Alejarse) return false;
        Vector3 pecho = yo + Vector3.up * 0.8f;
        if ((tiburon.position - pecho).sqrMagnitude > AlcanceGolpe * AlcanceGolpe) return false;
        SonidosMundo.Uno("espada_golpe", tiburon.position, 0.7f, 0.8f, 15f, 0.05f);
        golpesRecibidos++;
        if (golpesRecibidos >= GolpesRendirse) { Rendirse(); return true; }
        fase = Fase.Alejarse;
        tFase = Random.Range(8f, 11f);
        Notificaciones.Mostrar("Le das en el hocico: el tiburón se aparta", Notificaciones.Tipo.Info, 2f);
        return true;
    }

    // Tras varios golpes se rinde: se va del todo, deja carne y pasa un buen rato antes de que llegue otro
    void Rendirse()
    {
        Personaje p = Personaje.Instancia;
        Inventario inv = p != null ? p.GetComponent<Inventario>() : null;
        int n = inv != null ? inv.Recibir(Inventario.Carne, CarneQueDeja) : 0;
        // Lo que no cabe en la mochila va a la bodega de tu barco si está cerca (no se pierde)
        int aBodega = 0;
        if (n < CarneQueDeja && p != null && p.barco != null
            && (p.barco.transform.position - p.transform.position).sqrMagnitude < DistanciaBodega * DistanciaBodega)
        {
            Bodega bd = p.barco.GetComponent<Bodega>();
            if (bd != null)
            {
                aBodega = Mathf.Min(CarneQueDeja - n, bd.Libre);
                if (aBodega > 0) bd.Fijar(Inventario.Carne, bd.Cantidad(Inventario.Carne) + aBodega);
            }
        }
        string msj = n > 0 && aBodega > 0 ? "El tiburón se rinde y huye: +" + n + " carne de tiburón (y " + aBodega + " a la bodega)"
                   : n > 0 ? "El tiburón se rinde y huye: +" + n + " carne de tiburón"
                   : aBodega > 0 ? "El tiburón se rinde y huye: +" + aBodega + " carne de tiburón a la bodega del barco (mochila llena)"
                   : "El tiburón se rinde y huye (no te cabe la carne en la mochila ni en la bodega)";
        Notificaciones.Mostrar(msj, Notificaciones.Tipo.Info, 3f);
        Quitar();
        tAbajo = 0f;
        tChequeo = Random.Range(40f, 60f);
    }

    // Aguas hondas: debajo del pirata no hay fondo (ni pecio, ni roca) en varios metros
    static bool AguaHonda(Vector3 yo)
    {
        return !Physics.Raycast(yo, Vector3.down, FondoHondo, ~0, QueryTriggerInteraction.Ignore);
    }

    void Aparecer(Vector3 yo, bool sangre, Transform pirata)
    {
        // Busca un punto de la ronda que esté en agua libre (no dentro de una isla, una roca o un pecio).
        // Si ninguno sirve (estás pegado a la costa), esta vez no aparece.
        radio = RadioInicial;
        bool libre = false;
        float a0 = Random.Range(0f, Mathf.PI * 2f);
        for (int i = 0; i < 8 && !libre; i++)
        {
            angulo = a0 + i * Mathf.PI * 0.25f;
            Vector3 q = PuntoCirculo(yo);
            libre = Suelo(q, pirata) + 0.8f <= Olas.Altura(q) - 1.2f;
        }
        if (!libre) return;

        if (malla == null) malla = MallaTiburon();
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Tiburón", color = new Color(0.36f, 0.42f, 0.48f) };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.45f);
        }
        var g = new GameObject("Tiburón");
        g.transform.SetParent(transform, false);
        g.AddComponent<MeshFilter>().sharedMesh = malla;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        tiburon = g.transform;
        sentido = Random.value < 0.5f ? 1f : -1f;
        tiburon.position = PuntoCirculo(yo);
        antes = tiburon.position;
        tSuelo = 0f; tGiro = 0f; sueloY = float.NegativeInfinity;
        fase = Fase.Rondar;
        golpesRecibidos = 0;
        tFase = sangre ? Random.Range(5f, 8f) : Random.Range(10f, 16f);
        Notificaciones.Mostrar(sangre ? "Huele tu sangre: una sombra se acerca rápido…" : "Una sombra da vueltas a tu alrededor…", Notificaciones.Tipo.Alerta, 2.5f, "alerta");
    }

    void Quitar()
    {
        if (tiburon != null) Destroy(tiburon.gameObject);
        tiburon = null;
    }

    // ---------- Sangre ----------
    // Al morder suelta una nube roja oscura que se abre despacio y se desvanece en unos segundos
    void NubeSangre(Vector3 donde)
    {
        if (PerfilGrafico.Actual == PerfilGrafico.Nivel.Bajo) return;
        if (sangre == null) CrearSangre();
        if (sangre == null) return;
        int n = Mathf.Max(4, Mathf.RoundToInt(12 * PerfilGrafico.Ahora.particulas));
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < n; i++)
        {
            ep.position = donde + Random.insideUnitSphere * 0.35f;
            ep.velocity = Random.insideUnitSphere * 0.35f + Vector3.up * 0.05f;
            ep.startSize = Random.Range(0.35f, 0.7f);
            ep.startLifetime = Random.Range(2.5f, 4f);
            ep.startColor = new Color(Random.Range(0.35f, 0.5f), 0.02f, 0.03f, Random.Range(0.35f, 0.55f));
            sangre.Emit(ep, 1);
        }
    }

    void CrearSangre()
    {
        var g = new GameObject("Sangre en el agua");
        g.transform.SetParent(transform, false);
        sangre = g.AddComponent<ParticleSystem>();
        sangre.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sangre.main;
        main.loop = true; main.playOnAwake = false;   // en bucle para que siga simulando lo que se emite
        main.maxParticles = 60; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        var em = sangre.emission; em.enabled = false;   // solo sale con Emit
        var forma = sangre.shape; forma.enabled = false;
        // Se abre (crece al doble y medio) y se desvanece
        var tam = sangre.sizeOverLifetime; tam.enabled = true;
        tam.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.5f));
        var col = sangre.colorOverLifetime; col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                   new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(gr);
        // Se frena enseguida: la sangre se queda flotando donde fue la mordida
        var fr = sangre.limitVelocityOverLifetime; fr.enabled = true; fr.limit = 0.05f; fr.dampen = 0.08f;
        var r = g.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        Shader sh = Resources.Load<Shader>("Shaders/Lluvia");   // el mismo de la lluvia y las burbujas: transparente, color por partícula
        if (sh == null) sh = Shader.Find("Pirata/Lluvia");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        if (sh == null) { Destroy(g); sangre = null; return; }
        r.sharedMaterial = new Material(sh);
        sangre.Play();
    }

    Vector3 PuntoCirculo(Vector3 yo)
    {
        Vector3 q = yo + new Vector3(Mathf.Cos(angulo) * radio, Mathf.Sin(angulo * 0.5f) * 1.5f, Mathf.Sin(angulo) * radio);
        q.y = Mathf.Min(q.y, Olas.Altura(q) - 1.5f);   // nunca se sale del agua
        return q;
    }

    void Mover(Personaje p, Vector3 yo, float dt)
    {
        Vector3 c = tiburon.position;
        // Si te alejaste mucho (por ejemplo te fuiste nadando rápido), vuelve a empezar la ronda desde la bruma
        if ((c - yo).sqrMagnitude > 60f * 60f) { radio = RadioInicial; fase = Fase.Rondar; tFase = 8f; tiburon.position = PuntoCirculo(yo); antes = tiburon.position; return; }

        tFase -= dt;
        Vector3 destino;
        float vel;
        switch (fase)
        {
            case Fase.Rondar:
                // Con poca vida huele la sangre: cierra el círculo el doble de rápido y embiste antes
                bool sangre = Sangra(p);
                if (sangre) tFase -= dt;
                radio = Mathf.MoveTowards(radio, RadioFinal, dt * (sangre ? 2.4f : 1.2f));
                angulo += sentido * dt * 3.2f / Mathf.Max(radio, 1f);   // unos 3 m/s alrededor
                destino = PuntoCirculo(yo);
                vel = 5f;
                if (tFase <= 0f) { fase = Fase.Embestir; tFase = 4f; AvisoEmbestida(); }
                break;
            case Fase.Embestir:
                destino = yo + Vector3.up * 0.8f;   // a la altura del pecho
                vel = 7.5f;
                if ((c - destino).sqrMagnitude < 1.4f * 1.4f)
                {
                    p.RecibirDano(Mordida);
                    NubeSangre(Vector3.Lerp(c, destino, 0.5f));
                    Notificaciones.Mostrar("¡Un tiburón te muerde! Sal del agua", Notificaciones.Tipo.Peligro, 2.5f, "alerta");
                    Vibrar();
                    Alejarse();
                }
                else if (tFase <= 0f) Alejarse();   // no te alcanzó: se va y lo intenta otra vez
                break;
            default:   // Alejarse
                Vector3 fuera = c - yo; fuera.y = 0f;
                if (fuera.sqrMagnitude < 0.01f) fuera = Vector3.forward;
                destino = c + fuera.normalized * 6f;
                vel = 5.5f;
                if (tFase <= 0f || fuera.sqrMagnitude > RadioInicial * RadioInicial)
                {
                    fase = Fase.Rondar;
                    tFase = Random.Range(8f, 14f);
                    radio = Mathf.Min(fuera.magnitude, RadioInicial);
                    angulo = Mathf.Atan2(fuera.z, fuera.x);
                }
                break;
        }
        // No atraviesa el fondo ni las islas: nada por encima del suelo y, si al rondar topa con una isla, da la vuelta
        float agua = Olas.Altura(destino) - 1.2f;
        // Si buceas cerca de la superficie, al rondar sube hasta que la aleta del lomo asoma sobre el agua:
        // así se ve llegar desde arriba (y al sacar la cabeza)
        bool aleta = fase == Fase.Rondar && yo.y > Olas.Altura(yo) - 5f;
        float techo = aleta ? Olas.Altura(destino) - 0.55f : agua;
        if (aleta) destino.y = techo;
        tSuelo -= dt;
        if (fase == Fase.Embestir)
        {
            // Al embestir mira el fondo un poco por delante: si hay roca más alta que tú en medio, desiste
            // (se aleja y vuelve a rondar) en vez de atravesarla; si no, pasa por encima del fondo
            Vector3 hacia = destino - c;
            Vector3 frente = hacia.sqrMagnitude > 4f ? c + hacia.normalized * 2f : destino;
            if (tSuelo <= 0f) { tSuelo = 0.25f; sueloY = Suelo(frente, p.transform); }
            if (sueloY > destino.y + 0.7f) { Alejarse(); tSuelo = 0f; }
            else destino.y = Mathf.Max(destino.y, sueloY + 0.6f);
        }
        else
        {
            if (tSuelo <= 0f) { tSuelo = 0.25f; sueloY = Suelo(destino, p.transform); }
            tGiro -= dt;
            if (sueloY + 0.8f > agua && tGiro <= 0f)
            {
                tGiro = 2f;
                if (fase == Fase.Rondar) sentido = -sentido;
                else { fase = Fase.Rondar; tFase = Random.Range(8f, 14f); }
            }
            destino.y = Mathf.Max(destino.y, sueloY + 0.8f);
        }
        destino.y = Mathf.Min(destino.y, techo);
        tiburon.position = Vector3.MoveTowards(c, destino, vel * dt);

        // Mira hacia donde nada, con un vaivén de cola
        Vector3 mov = tiburon.position - antes;
        antes = tiburon.position;
        if (mov.sqrMagnitude > 1e-6f)
        {
            Quaternion mira = Quaternion.LookRotation(mov, Vector3.up);
            mira *= Quaternion.Euler(0f, Mathf.Sin(Time.time * (fase == Fase.Embestir ? 9f : 4f)) * 6f, 0f);
            tiburon.rotation = Quaternion.Slerp(tiburon.rotation, mira, 1f - Mathf.Exp(-5f * dt));
        }
    }

    // Altura del fondo (roca, arena, pecio) bajo un punto; sin contar al pirata. Si no hay nada cerca, muy abajo.
    static float Suelo(Vector3 q, Transform pirata)
    {
        int n = Physics.RaycastNonAlloc(q + Vector3.up * 3f, Vector3.down, golpes, 40f, ~0, QueryTriggerInteraction.Ignore);
        float y = float.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            Transform t = golpes[i].transform;
            if (t == pirata || t.IsChildOf(pirata)) continue;
            if (golpes[i].rigidbody != null) continue;   // barcos y cosas que flotan no son fondo
            if (golpes[i].point.y > y) y = golpes[i].point.y;
        }
        return y;
    }

    // Al lanzarse a morder suena un golpe de agua sordo y grave (los sonidos ya existentes, con el tono muy bajo),
    // para que quien bucea pueda girarse y darle en el hocico a tiempo
    void AvisoEmbestida()
    {
        if (tiburon == null) return;
        SonidosMundo.Uno("chapuzon", tiburon.position, 1f, 0.45f, 30f, 1f);
        SonidosMundo.Uno("agua_casco", tiburon.position, 0.8f, 0.5f, 30f, 1f);
    }

    void Alejarse()
    {
        fase = Fase.Alejarse;
        tFase = Random.Range(4f, 6f);
    }

    static void Vibrar()
    {
#if UNITY_ANDROID || UNITY_IOS
        if (Application.isMobilePlatform) Handheld.Vibrate();
#endif
    }

    // Un tiburón sencillo de unos 2,6 m (mira hacia +Z): cuerpo en rombo de dos tramos, aleta de lomo y cola alta.
    // Las aletas llevan vértices propios por cada cara para que la luz les dé bien de los dos lados.
    static Mesh MallaTiburon()
    {
        const float an = 0.28f, al = 0.38f;
        var v = new Vector3[]
        {
            new Vector3(0f, -0.05f, 1.3f),                                // 0 hocico
            new Vector3(an, 0f, 0.35f), new Vector3(0f, al, 0.35f),       // 1, 2 lomo
            new Vector3(-an, 0f, 0.35f), new Vector3(0f, -al * 0.8f, 0.35f), // 3, 4 panza
            new Vector3(0.06f, 0f, -0.95f), new Vector3(0f, 0.08f, -0.95f), // 5, 6 donde nace la cola
            new Vector3(-0.06f, 0f, -0.95f), new Vector3(0f, -0.07f, -0.95f), // 7, 8
            // Aleta del lomo (dos caras)
            new Vector3(0f, 0.33f, 0.15f), new Vector3(0f, 0.85f, -0.15f), new Vector3(0f, 0.3f, -0.35f),   // 9, 10, 11
            new Vector3(0f, 0.33f, 0.15f), new Vector3(0f, 0.85f, -0.15f), new Vector3(0f, 0.3f, -0.35f),   // 12, 13, 14
            // Cola (dos caras): el lóbulo de arriba más alto
            new Vector3(0f, 0f, -0.9f), new Vector3(0f, 0.7f, -1.35f), new Vector3(0f, -0.4f, -1.25f),     // 15, 16, 17
            new Vector3(0f, 0f, -0.9f), new Vector3(0f, 0.7f, -1.35f), new Vector3(0f, -0.4f, -1.25f),     // 18, 19, 20
            // Aletas de los lados (dos caras cada una)
            new Vector3(an * 0.8f, -0.12f, 0.45f), new Vector3(0.75f, -0.35f, 0.05f), new Vector3(an * 0.8f, -0.12f, 0.1f),   // 21, 22, 23
            new Vector3(an * 0.8f, -0.12f, 0.45f), new Vector3(0.75f, -0.35f, 0.05f), new Vector3(an * 0.8f, -0.12f, 0.1f),   // 24, 25, 26
            new Vector3(-an * 0.8f, -0.12f, 0.45f), new Vector3(-0.75f, -0.35f, 0.05f), new Vector3(-an * 0.8f, -0.12f, 0.1f), // 27, 28, 29
            new Vector3(-an * 0.8f, -0.12f, 0.45f), new Vector3(-0.75f, -0.35f, 0.05f), new Vector3(-an * 0.8f, -0.12f, 0.1f), // 30, 31, 32
        };
        var tri = new int[]
        {
            0, 1, 2,  0, 2, 3,  0, 3, 4,  0, 4, 1,          // hocico a la mitad
            1, 5, 6,  1, 6, 2,  2, 6, 7,  2, 7, 3,          // mitad a la cola
            3, 7, 8,  3, 8, 4,  4, 8, 5,  4, 5, 1,
            5, 8, 7,  5, 7, 6,                              // tapa de atrás
            9, 10, 11,  12, 14, 13,                         // aleta del lomo
            15, 16, 17,  18, 20, 19,                        // cola
            21, 22, 23,  24, 26, 25,                        // aleta derecha
            27, 29, 28,  30, 31, 32,                        // aleta izquierda
        };
        var m = new Mesh { name = "Tiburón", vertices = v, triangles = tri };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
