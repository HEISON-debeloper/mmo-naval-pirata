using UnityEngine;

// Kraken, paso 1: en aguas lejanas (a más de 6 km del inicio), mientras vas en tu barco, a veces el agua hierve
// bajo el casco. Es el aviso: unos segundos después asoman tentáculos alrededor y golpean el barco (daño al casco,
// el barco se sacude y el celular vibra). Si navegas rápido cuando hierve el agua, lo dejas atrás.
// Los tentáculos son mallas sencillas hechas por código (unos cientos de vértices), así que existe en todos los
// perfiles gráficos, Android incluido (en el perfil Bajo no hacen sombra).
public class Kraken : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Kraken").AddComponent<Kraken>(); }

    public static Kraken I { get; private set; }

    const float DistanciaMinima = 6000f;   // metros desde el inicio: más cerca no hay kraken
    const float EsperaPrimera = 60f;       // segundos en aguas lejanas antes del primer chequeo
    const float CadaChequeo = 20f;         // cada cuánto se mira si aparece
    const float Probabilidad = 0.12f;      // en cada chequeo
    const float TiempoAviso = 6f;          // segundos que hierve el agua antes de que asomen los tentáculos
    const float TiempoAtaque = 14f;        // segundos que golpea
    const float TiempoHundirse = 3f;       // lo que tardan en volver al fondo
    const float RadioEscape = 30f;         // si el barco se aleja esto del sitio, lo deja atrás
    const float DanoGolpe = 0.04f;         // parte de la vida del casco que quita cada golpe
    const float LargoTentaculo = 9f;

    enum Fase { Nada, Aviso, Ataque, Hundirse }

    Fase fase;
    float tFase, tChequeo = EsperaPrimera, tGolpe, tLejos;
    Vector3 centro;                 // dónde está el kraken (se corre con el origen flotante)
    Transform[] tentaculos;
    float[] fases, golpeT;          // fase del vaivén de cada tentáculo y cuánto le queda al golpe en curso
    ControlBarco victima;
    static Mesh malla;
    static Material material;

    void Awake() { I = this; OrigenFlotante.AlMover += Correr; }
    void OnDestroy() { if (I == this) I = null; OrigenFlotante.AlMover -= Correr; Quitar(); }
    void Correr(Vector3 c) => centro -= c;   // los tentáculos son del mundo y se corren solos; el centro, a mano

    public bool Activo => fase != Fase.Nada;

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Personaje p = Personaje.Instancia;
        ControlBarco b = p != null ? p.barco : null;
        bool enSuBarco = b != null && p.BarcoActual == b;
        VidaBarco vida = b != null ? b.GetComponent<VidaBarco>() : null;

        if (fase == Fase.Nada)
        {
            if (!enSuBarco || vida == null || vida.Hundido) return;
            Vector3 m = OrigenFlotante.AMundo(b.transform.position);
            if (new Vector2(m.x, m.z).magnitude < DistanciaMinima) { tChequeo = Mathf.Max(tChequeo, EsperaPrimera * 0.5f); return; }
            tChequeo -= dt;
            if (tChequeo > 0f) return;
            tChequeo = CadaChequeo;
            if (Random.value > Probabilidad) return;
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
        for (int s = 0; s <= tramos; s++)
        {
            float f = (float)s / tramos;
            float ang = curva * f * f * Mathf.Deg2Rad;              // casi recto abajo, muy curvo en la punta
            Vector3 dir = new Vector3(0f, Mathf.Cos(ang), Mathf.Sin(ang));
            Vector3 lado = Vector3.right;
            Vector3 normal = Vector3.Cross(lado, dir);
            float r = Mathf.Lerp(radioBase, radioPunta, f);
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
