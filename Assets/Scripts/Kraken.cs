using UnityEngine;

// Kraken, paso 1: en aguas lejanas (a más de 6 km del inicio), mientras vas en tu barco, a veces el agua hierve
// bajo el casco. Es el aviso: unos segundos después asoman tentáculos alrededor y golpean el barco (daño al casco,
// el barco se sacude y el celular vibra). Si navegas rápido cuando hierve el agua, lo dejas atrás.
// Los tentáculos son mallas sencillas hechas por código (unos cientos de vértices), así que existe en todos los
// perfiles gráficos, Android incluido (en el perfil Bajo no hacen sombra).
// Paso 2: los cañonazos y la espada hieren los tentáculos; con suficiente daño el kraken suelta el barco antes
// (y tarda más en volver). No usa colisionadores: se mide la distancia a la espina de cada tentáculo.
// Paso 3: si lo vences (no si escapas o se cansa), deja tinta de kraken, botín raro que el mercader paga bien.
// Paso 4: con un barómetro en la mochila, al cruzar a las aguas del kraken (o salir de ellas) llega un aviso,
// y la carta dice «aguas del kraken» mientras estás en ellas.
// Rumor: el mercader cuenta dónde lo han visto (marca «Kraken avistado» en la carta). Cerca de esa marca
// sale mucho más seguido; al vencerlo cerca de ella, la marca se quita.
// Vencerlo también suma fama pirata (vale como 3 piratas vencidos).
public class Kraken : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Kraken").AddComponent<Kraken>(); }

    public static Kraken I { get; private set; }

    const float DistanciaMinima = 6000f;   // metros desde el inicio: más cerca no hay kraken
    const float EsperaPrimera = 60f;       // segundos en aguas lejanas antes del primer chequeo
    const float CadaChequeo = 20f;         // cada cuánto se mira si aparece
    const float Probabilidad = 0.12f;      // en cada chequeo
    const float ProbabilidadNoche = 0.22f; // de noche sube con más ganas
    const float TiempoAviso = 6f;          // segundos que hierve el agua antes de que asomen los tentáculos
    const float TiempoAtaque = 14f;        // segundos que golpea
    const float TiempoHundirse = 3f;       // lo que tardan en volver al fondo
    const float RadioEscape = 30f;         // si el barco se aleja esto del sitio, lo deja atrás
    const float DanoGolpe = 0.04f;         // parte de la vida del casco que quita cada golpe
    const float LargoTentaculo = 9f;
    const float VidaAtaque = 100f;         // aguante del kraken en cada ataque
    public const float DanoBala = 20f;     // cada cañonazo que da en un tentáculo
    public const float DanoEspada = 9f;    // cada tajo de espada
    const int TintaMin = 2, TintaMax = 4;  // tinta que deja al vencerlo
    public const string MarcaAvistado = "Kraken avistado";
    const float RadioAvistado = 600f;      // cerca de la marca del rumor sale mucho más seguido
    const float ProbabilidadAvistado = 0.45f;

    enum Fase { Nada, Aviso, Ataque, Hundirse }

    Fase fase;
    float tFase, tChequeo = EsperaPrimera, tGolpe, tLejos, vidaKraken;
    Vector3 centro;                 // dónde está el kraken (se corre con el origen flotante)
    Transform[] tentaculos;
    float[] fases, golpeT, dolorT;  // fase del vaivén, cuánto le queda al golpe en curso y al respingo de dolor
    static Vector3[] espina;        // puntos del centro del tentáculo (en su espacio local) y su grosor
    static float[] grosor;
    ControlBarco victima;
    static Mesh malla;
    static Material material;

    void Awake() { I = this; OrigenFlotante.AlMover += Correr; }
    void OnDestroy() { if (I == this) I = null; OrigenFlotante.AlMover -= Correr; Quitar(); }
    void Correr(Vector3 c) => centro -= c;   // los tentáculos son del mundo y se corren solos; el centro, a mano

    public bool Activo => fase != Fase.Nada;

    // Paso 4: ¿esta posición (del mundo, no la local del origen flotante) está en aguas del kraken?
    public static bool AguasDelKraken(Vector3 mundo) => new Vector2(mundo.x, mundo.z).magnitude >= DistanciaMinima;

    // Aviso del barómetro al cruzar el límite. Para salir hay que volver 100 m más adentro, así no avisa
    // una y otra vez si navegas justo por la orilla. La primera vez solo toma nota (al cargar no avisa).
    int estadoAguas = -1;           // -1 sin mirar, 0 fuera, 1 dentro
    Inventario invAviso;
    void AvisoBarometro(Personaje p)
    {
        if (p == null) return;
        Vector3 m = OrigenFlotante.AMundo(p.transform.position);
        float lejos = new Vector2(m.x, m.z).magnitude;
        int ahora = lejos >= DistanciaMinima ? 1 : lejos < DistanciaMinima - 100f ? 0 : estadoAguas;
        if (ahora == -1) ahora = 0;
        if (ahora == estadoAguas) return;
        bool primera = estadoAguas == -1;
        estadoAguas = ahora;
        if (primera) return;
        if (invAviso == null) invAviso = p.GetComponent<Inventario>();
        if (!ModoCreativo.Activo && (invAviso == null || !invAviso.Tiene(Inventario.Barometro))) return;
        if (ahora == 1)
            Notificaciones.Mostrar("El mercurio del barómetro tiembla sin tormenta: entras en aguas del kraken", Notificaciones.Tipo.Alerta, 5f);
        else
            Notificaciones.Mostrar("El barómetro se calma: dejas atrás las aguas del kraken", Notificaciones.Tipo.Info, 3f);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Personaje p = Personaje.Instancia;
        ControlBarco b = p != null ? p.barco : null;
        bool enSuBarco = b != null && p.BarcoActual == b;
        VidaBarco vida = b != null ? b.GetComponent<VidaBarco>() : null;
        AvisoBarometro(p);

        if (fase == Fase.Nada)
        {
            if (!enSuBarco || vida == null || vida.Hundido) return;
            Vector3 m = OrigenFlotante.AMundo(b.transform.position);
            if (new Vector2(m.x, m.z).magnitude < DistanciaMinima) { tChequeo = Mathf.Max(tChequeo, EsperaPrimera * 0.5f); return; }
            bool enMarca = AvisoMarca(b.transform.position);
            tChequeo -= dt;
            if (tChequeo > 0f) return;
            tChequeo = CadaChequeo;
            float prob = CicloDia.EsDeNoche ? ProbabilidadNoche : Probabilidad;
            if (enMarca) prob = Mathf.Max(prob, ProbabilidadAvistado);
            if (Random.value > prob) return;
            Empezar(b);
            return;
        }

        // Si el barco ya no está (lo cambiaste, se hundió o bajaste a tierra lejos), el kraken se va
        if (victima == null || victima != b || vida == null || vida.Hundido)
        {
            if (fase != Fase.Hundirse) EmpezarHundirse(null);
            Animar(dt, null);
            // Antes el tiempo no corría aquí: si el barco se hundía durante el ataque, los tentáculos
            // se quedaban para siempre y el kraken no volvía a salir
            tFase -= dt;
            if (tFase <= 0f) { Quitar(); fase = Fase.Nada; }
            return;
        }

        Vector3 d = victima.transform.position - centro; d.y = 0f;
        bool lejos = d.sqrMagnitude > RadioEscape * RadioEscape;
        tFase -= dt;
        switch (fase)
        {
            case Fase.Aviso:
                if (lejos) { Terminar("Dejas atrás el agua que hierve. Algo enorme se queda en el fondo…"); break; }
                if (Random.value < dt * 2f) SonidosMundo.Uno("agua_casco", centro + Random.insideUnitSphere * 8f, 0.7f, Random.Range(0.4f, 0.55f), 40f, 0.3f);
                if (tFase <= 0f) Asomar();
                break;
            case Fase.Ataque:
                if (lejos) { tLejos += dt; if (tLejos > 1.5f) { EmpezarHundirse("¡Escapas del kraken! Sus tentáculos se hunden tras tu estela"); break; } }
                else tLejos = 0f;
                tGolpe -= dt;
                if (tGolpe <= 0f && !lejos) { tGolpe = Random.Range(1.8f, 3f); Golpear(vida); }
                if (tFase <= 0f) EmpezarHundirse("El kraken suelta tu barco y se hunde en lo hondo");
                break;
            case Fase.Hundirse:
                if (tFase <= 0f) { Quitar(); fase = Fase.Nada; }
                break;
        }
        Animar(dt, victima);
    }

    void Empezar(ControlBarco b)
    {
        victima = b;
        centro = b.transform.position;
        fase = Fase.Aviso;
        tFase = TiempoAviso;
        tLejos = 0f;
        Notificaciones.Mostrar("El agua hierve bajo el casco… ¡algo enorme sube! Iza todo el trapo", Notificaciones.Tipo.Peligro, 4f, "alerta");
        SonidosMundo.Uno("chapuzon", centro, 1f, 0.35f, 60f);
        Vibrar();
    }

    // Asoman de 3 a 4 tentáculos alrededor del barco, en agua libre (no dentro de una isla, una roca u otro barco)
    void Asomar()
    {
        if (malla == null) malla = MallaTentaculo();
        if (material == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            material = new Material(sh) { name = "Kraken", color = new Color(0.42f, 0.16f, 0.2f) };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.6f);
        }
        BoxCollider bc = victima.GetComponent<BoxCollider>();
        float medio = bc != null ? Mathf.Max(bc.size.x, bc.size.z) * 0.5f : 8f;
        int n = Random.Range(3, 5);
        tentaculos = new Transform[n];
        fases = new float[n];
        golpeT = new float[n];
        dolorT = new float[n];
        vidaKraken = VidaAtaque;
        bool sombras = PerfilGrafico.Actual != PerfilGrafico.Nivel.Bajo;
        float a0 = Random.Range(0f, Mathf.PI * 2f);
        int puestos = 0;
        Vector3 c = victima.transform.position;
        for (int i = 0; i < n; i++)
        {
            float a = a0 + i * Mathf.PI * 2f / n + Random.Range(-0.3f, 0.3f);
            Vector3 q = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (medio * Random.Range(0.6f, 0.9f) + 3f);
            if (!AguaLibre(q, victima.transform)) continue;
            var g = new GameObject("Tentáculo del kraken");
            g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = malla;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = sombras ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = sombras;
            q.y = Olas.Altura(q) - LargoTentaculo;   // empieza bajo el agua y sube
            g.transform.position = q;
            tentaculos[i] = g.transform;
            fases[i] = Random.Range(0f, 10f);
            puestos++;
        }
        if (puestos == 0) { Terminar(null); return; }   // pegado a la costa: esta vez no sale
        fase = Fase.Ataque;
        tFase = TiempoAtaque;
        tGolpe = 1.5f;
        centro = c;
        Notificaciones.Mostrar("¡KRAKEN! Sus tentáculos rodean tu barco. ¡Huye a toda vela!", Notificaciones.Tipo.Peligro, 4f, "alerta");
        SonidosMundo.Uno("chapuzon", c, 1f, 0.3f, 80f);
        Vibrar();
    }

    static bool AguaLibre(Vector3 q, Transform barco)
    {
        if (!Physics.Raycast(q + Vector3.up * 40f, Vector3.down, out RaycastHit h, 70f, ~0, QueryTriggerInteraction.Ignore)) return true;
        if (h.transform.IsChildOf(barco)) return true;           // el propio casco no estorba
        return h.point.y < Olas.Altura(q) - 6f;                   // fondo hondo: sí; isla, roca u otro barco: no
    }

    // Un tentáculo se lanza sobre la borda: el casco pierde vida y el barco se sacude hacia ese lado
    void Golpear(VidaBarco vida)
    {
        if (tentaculos == null) return;
        int k = Random.Range(0, tentaculos.Length);
        for (int i = 0; i < tentaculos.Length && tentaculos[k] == null; i++) k = (k + 1) % tentaculos.Length;
        if (tentaculos[k] == null) return;
        golpeT[k] = 0.9f;
        Vector3 donde = tentaculos[k].position; donde.y = victima.transform.position.y;
        vida.Dano(vida.vidaMaxima * DanoGolpe);
        Rigidbody rb = victima.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic)
            rb.AddForceAtPosition(Vector3.down * rb.mass * 1.2f, Vector3.Lerp(victima.transform.position, donde, 0.6f), ForceMode.Impulse);
        SonidosMundo.Uno("crujido", donde, 1f, Random.Range(0.55f, 0.7f), 50f);
        SonidosMundo.Uno("chapuzon", donde, 0.8f, 0.5f, 50f, 0.2f);
        Notificaciones.Mostrar("¡Un tentáculo golpea el casco!", Notificaciones.Tipo.Peligro, 1.5f, "alerta", "kraken_golpe");
        Vibrar();
    }

    // Hiere al tentáculo que pase a menos de 'radio' de 'punto' (bala o espada). Devuelve si le dio.
    // Solo mientras ataca: al hundirse ya no se le puede herir.
    public bool Herir(Vector3 punto, float radio, float dano)
    {
        if (fase != Fase.Ataque || tentaculos == null || espina == null) return false;
        for (int i = 0; i < tentaculos.Length; i++)
        {
            Transform tr = tentaculos[i];
            if (tr == null) continue;
            Vector3 local = tr.InverseTransformPoint(punto);
            if (local.sqrMagnitude > (LargoTentaculo + radio) * (LargoTentaculo + radio)) continue;
            for (int k = 0; k < espina.Length; k++)
            {
                float r = grosor[k] + radio;
                if ((local - espina[k]).sqrMagnitude > r * r) continue;
                Herido(i, tr.TransformPoint(espina[k]), dano);
                return true;
            }
        }
        return false;
    }

    void Herido(int i, Vector3 donde, float dano)
    {
        dolorT[i] = 0.6f;
        golpeT[i] = 0f;
        vidaKraken -= dano;
        SonidosMundo.Uno("espada_golpe", donde, 0.9f, Random.Range(0.45f, 0.6f), 40f, 0.1f);
        SonidosMundo.Uno("chapuzon", donde, 0.5f, 0.7f, 40f, 0.2f);
        if (vidaKraken <= 0f)
        {
            EmpezarHundirse(null);
            Notificaciones.Mostrar("¡El kraken, herido, suelta tu barco y se hunde en lo hondo! " + DarTinta(), Notificaciones.Tipo.Info, 5f);
            Fama.KrakenVencido();   // la hazaña suma fama pirata (se guarda con la de los piratas vencidos)
            // Vencido junto a la marca del rumor: ya no hace falta en la carta
            Navegacion nav = Navegacion.Instancia;
            int k = victima != null ? MarcaCerca(victima.transform.position) : -1;
            if (nav != null && k >= 0) nav.Marcas.RemoveAt(k);
            tChequeo = Random.Range(600f, 900f);   // escarmentado, tarda más en volver
        }
        else if (vidaKraken < VidaAtaque * 0.5f && vidaKraken + dano >= VidaAtaque * 0.5f)
            Notificaciones.Mostrar("¡El kraken sangra tinta! Sigue golpeando", Notificaciones.Tipo.Info, 2f, null, "kraken_herido");
    }

    // ---------- Rumor del mercader ----------
    // Índice de la marca «Kraken avistado» a menos de RadioAvistado de esta posición (local), o -1.
    static int MarcaCerca(Vector3 local)
    {
        Navegacion nav = Navegacion.Instancia;
        if (nav == null) return -1;
        for (int k = 0; k < nav.Marcas.Count; k++)
        {
            Navegacion.Marca mk = nav.Marcas[k];
            if (mk == null || mk.nombre != MarcaAvistado) continue;
            Vector3 d = mk.pos - local; d.y = 0f;
            if (d.sqrMagnitude < RadioAvistado * RadioAvistado) return k;
        }
        return -1;
    }

    // Al llegar navegando a la marca del rumor: un aviso (una vez por visita) y el kraken deja de hacerse esperar,
    // así el rumor cumple aunque vengas de otro encuentro. Para volver a avisar hay que alejarse 100 m más del radio.
    bool enZonaMarca;
    bool AvisoMarca(Vector3 local)
    {
        bool dentro = MarcaCerca(local) >= 0;
        if (dentro)
        {
            if (!enZonaMarca)
            {
                enZonaMarca = true;
                tChequeo = Mathf.Min(tChequeo, CadaChequeo);
                Notificaciones.Mostrar("Llegas a donde vieron al kraken: el agua está demasiado quieta. Ten listos los cañones",
                    Notificaciones.Tipo.Alerta, 5f, null, "kraken_marca");
            }
            return true;
        }
        if (enZonaMarca && !MarcaCercaRadio(local, RadioAvistado + 100f)) enZonaMarca = false;
        return false;
    }

    static bool MarcaCercaRadio(Vector3 local, float radio)
    {
        Navegacion nav = Navegacion.Instancia;
        if (nav == null) return false;
        foreach (Navegacion.Marca mk in nav.Marcas)
        {
            if (mk == null || mk.nombre != MarcaAvistado) continue;
            Vector3 d = mk.pos - local; d.y = 0f;
            if (d.sqrMagnitude < radio * radio) return true;
        }
        return false;
    }

    // ¿Ya hay una marca del kraken en la carta? (el mercader no vende otra hasta vencerlo o borrarla)
    public static bool HayMarca()
    {
        Navegacion nav = Navegacion.Instancia;
        if (nav == null) return false;
        foreach (Navegacion.Marca mk in nav.Marcas) if (mk != null && mk.nombre == MarcaAvistado) return true;
        return false;
    }

    // Sitio (local) donde «lo han visto»: en las aguas del kraken más cercanas al mercader, en su mismo rumbo
    // desde el inicio y algo más adentro del límite, con un poco de azar.
    public static Vector3 SitioParaRumor(Vector3 desdeLocal, System.Random rnd)
    {
        Vector3 w = OrigenFlotante.AMundo(desdeLocal);
        Vector2 xz = new Vector2(w.x, w.z);
        float ang = xz.sqrMagnitude > 1f ? Mathf.Atan2(xz.y, xz.x) : (float)rnd.NextDouble() * Mathf.PI * 2f;
        ang += ((float)rnd.NextDouble() - 0.5f) * 0.6f;   // ±17° aprox.
        float radio = Mathf.Max(DistanciaMinima + 400f, xz.magnitude + 800f) + (float)rnd.NextDouble() * 600f;
        Vector3 sitio = new Vector3(Mathf.Cos(ang) * radio, 0f, Mathf.Sin(ang) * radio);
        return OrigenFlotante.ALocal(sitio);
    }

    // Paso 3: vencido, deja tinta (botín raro que el mercader paga bien). Va a la mochila y, si no cabe, a la bodega del barco.
    string DarTinta()
    {
        int total = Random.Range(TintaMin, TintaMax + 1);
        Personaje p = Personaje.Instancia;
        Inventario inv = p != null ? p.GetComponent<Inventario>() : null;
        int n = inv != null ? inv.Recibir(Inventario.Tinta, total) : 0;
        int aBodega = 0;
        Bodega bd = victima != null ? victima.GetComponent<Bodega>() : null;
        if (n < total && bd != null)
        {
            aBodega = Mathf.Min(total - n, bd.Libre);
            if (aBodega > 0) bd.Fijar(Inventario.Tinta, bd.Cantidad(Inventario.Tinta) + aBodega);
        }
        return n > 0 && aBodega > 0 ? "+" + n + " tinta de kraken (y " + aBodega + " a la bodega)"
             : n > 0 ? "+" + n + " tinta de kraken"
             : aBodega > 0 ? "+" + aBodega + " tinta de kraken a la bodega (mochila llena)"
             : "Su tinta se pierde en el agua (no te cabe en la mochila ni en la bodega)";
    }

    void EmpezarHundirse(string aviso)
    {
        fase = Fase.Hundirse;
        tFase = TiempoHundirse;
        if (aviso != null) Notificaciones.Mostrar(aviso, Notificaciones.Tipo.Info, 4f);
        tChequeo = Random.Range(300f, 480f);   // tarda en volver
    }

    void Terminar(string aviso)
    {
        Quitar();
        fase = Fase.Nada;
        if (aviso != null) Notificaciones.Mostrar(aviso, Notificaciones.Tipo.Info, 4f);
        tChequeo = Random.Range(300f, 480f);
    }

    // Suben, se mecen mirando al barco y, al golpear, se doblan sobre la borda. Al hundirse bajan.
    void Animar(float dt, ControlBarco barco)
    {
        if (tentaculos == null) return;
        float t = Time.time;
        for (int i = 0; i < tentaculos.Length; i++)
        {
            Transform tr = tentaculos[i];
            if (tr == null) continue;
            Vector3 pos = tr.position;
            float agua = Olas.Altura(pos);
            float meta = fase == Fase.Hundirse ? agua - LargoTentaculo - 2f : agua - 1.5f;
            pos.y = Mathf.MoveTowards(pos.y, meta, (fase == Fase.Hundirse ? 4f : 5f) * dt);
            tr.position = pos;
            Vector3 haciaBarco = barco != null ? barco.transform.position - pos : tr.forward;
            haciaBarco.y = 0f;
            if (haciaBarco.sqrMagnitude < 0.01f) haciaBarco = Vector3.forward;
            float vaiven = Mathf.Sin(t * 1.3f + fases[i]) * 12f;
            golpeT[i] = Mathf.Max(0f, golpeT[i] - dt);
            float golpe = golpeT[i] > 0f ? Mathf.Sin(golpeT[i] / 0.9f * Mathf.PI) * 40f : 0f;
            dolorT[i] = Mathf.Max(0f, dolorT[i] - dt);
            golpe -= dolorT[i] > 0f ? Mathf.Sin(dolorT[i] / 0.6f * Mathf.PI) * 35f : 0f;   // herido, se echa atrás
            tr.rotation = Quaternion.LookRotation(haciaBarco.normalized, Vector3.up)
                          * Quaternion.Euler(vaiven * 0.5f + golpe, Mathf.Sin(t * 0.9f + fases[i] * 2f) * 15f, vaiven);
        }
    }

    void Quitar()
    {
        if (tentaculos != null)
            foreach (Transform tr in tentaculos) if (tr != null) Destroy(tr.gameObject);
        tentaculos = null;
        victima = null;
    }

    static void Vibrar()
    {
#if UNITY_ANDROID || UNITY_IOS
        if (Application.isMobilePlatform) Handheld.Vibrate();
#endif
    }

    // Tentáculo de unos 9 m: tubo que se afina hacia la punta y se curva hacia +Z (hacia el barco) como un gancho.
    static Mesh MallaTentaculo()
    {
        const int tramos = 12, lados = 7;
        const float radioBase = 0.75f, radioPunta = 0.06f, curva = 150f;   // grados que se dobla en total
        var v = new Vector3[(tramos + 1) * lados + 1];
        var tri = new int[tramos * lados * 6 + lados * 3];
        Vector3 punto = Vector3.zero;
        float paso = LargoTentaculo / tramos;
        espina = new Vector3[tramos + 1];
        grosor = new float[tramos + 1];
        for (int s = 0; s <= tramos; s++)
        {
            float f = (float)s / tramos;
            float ang = curva * f * f * Mathf.Deg2Rad;              // casi recto abajo, muy curvo en la punta
            Vector3 dir = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
            Vector3 lado = Vector3.right;
            Vector3 normal = Vector3.Cross(lado, dir);
            float r = Mathf.Lerp(radioBase, radioPunta, f);
            espina[s] = punto;
            grosor[s] = Mathf.Max(r, 0.25f);   // la punta es fina: se le da un poco de margen
            for (int l = 0; l < lados; l++)
            {
                float a = l * Mathf.PI * 2f / lados;
                v[s * lados + l] = punto + (lado * Mathf.Cos(a) + normal * Mathf.Sin(a)) * r;
            }
            if (s < tramos) punto += dir * paso;
        }
        int punta = v.Length - 1;
        v[punta] = punto;
        int t = 0;
        for (int s = 0; s < tramos; s++)
            for (int l = 0; l < lados; l++)
            {
                int a = s * lados + l, b = s * lados + (l + 1) % lados;
                int c = a + lados, d = b + lados;
                tri[t++] = a; tri[t++] = c; tri[t++] = b;
                tri[t++] = b; tri[t++] = c; tri[t++] = d;
            }
        for (int l = 0; l < lados; l++)
        {
            tri[t++] = tramos * lados + l; tri[t++] = punta; tri[t++] = tramos * lados + (l + 1) % lados;
        }
        var m = new Mesh { name = "Tentáculo", vertices = v, triangles = tri };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
