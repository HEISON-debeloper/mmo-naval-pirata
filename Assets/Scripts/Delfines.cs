using System.Collections.Generic;
using UnityEngine;

// Delfines: de día, navegando rápido en mar abierto, a veces una manada de 2 a 4 delfines se pone
// junto a la proa y acompaña al barco un rato, nadando a su lado y saltando fuera del agua.
// Los marineros los toman por buena suerte: al aparecer sube un poco la moral de la tripulación. Se van si frenas, si cae la noche, si sale el kraken,
// si te acercas a tierra, si suenan cañonazos cerca, si llega una tormenta o al rato, por su cuenta. Con tormenta no aparecen.
// Sus posiciones se calculan desde el barco en cada cuadro, así el origen flotante no los afecta.
// En el perfil gráfico Bajo no hay delfines.
public class Delfines : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Delfines").AddComponent<Delfines>(); }

    public static Delfines I { get; private set; }

    const float VelocidadMinima = 3.5f;   // m/s del barco para que se animen a seguirlo
    const float CadaChequeo = 40f;        // cada cuánto se mira si aparecen
    const float Probabilidad = 0.3f;      // en cada chequeo
    const float TiempoCompania = 28f;     // segundos que acompañan (más o menos)
    const float TiempoLlegar = 3f;        // lo que tardan en ponerse a la par (y en irse)
    const float LibreDeTierra = 12f;      // sin roca ni isla a esta distancia de cada delfín
    const float FondoLibre = 5f;          // lo que está más hondo que esto (p. ej. un pecio) no cuenta como tierra
    const float AnimoTripulacion = 5f;    // moral que gana la tripulación al verlos (buena suerte)
    const float RadioEspanto = 80f;       // un cañonazo a esta distancia del barco los espanta

    enum Fase { Nada, Llegar, Acompanar, Irse }

    class Delfin
    {
        public Transform t;
        public Vector3 sitio;             // dónde va respecto al barco (x de lado, z adelante)
        public float periodo, fase, alto; // cada cuánto salta, en qué punto del salto va y cuánto sube
        public bool fuera;                // si en el cuadro anterior iba por encima del agua (para el chapuzón)
    }

    readonly List<Delfin> manada = new List<Delfin>();
    Fase fase;
    float tFase, tChequeo = CadaChequeo, tTierra;
    ControlBarco barco;
    static Mesh malla;
    static Material material;

    void Awake() { I = this; }
    void OnDestroy() { if (I == this) I = null; Quitar(); }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Personaje p = Personaje.Instancia;
        ControlBarco b = p != null ? p.barco : null;
        bool enSuBarco = b != null && p.BarcoActual == b;
        VidaBarco vida = b != null ? b.GetComponent<VidaBarco>() : null;
        Rigidbody rb = b != null ? b.GetComponent<Rigidbody>() : null;
        float vel = rb != null ? new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude : 0f;
        bool kraken = Kraken.I != null && Kraken.I.Activo;
        bool bajo = PerfilGrafico.Actual == PerfilGrafico.Nivel.Bajo;
        bool tormenta = Clima.Actual == Clima.Tiempo.Tormenta;   // con mar bravo se esconden en lo hondo

        if (fase == Fase.Nada)
        {
            if (bajo || !enSuBarco || vida == null || vida.Hundido || kraken || tormenta || CicloDia.EsDeNoche || vel < VelocidadMinima) return;
            tChequeo -= dt;
            if (tChequeo > 0f) return;
            tChequeo = CadaChequeo;
            if (Random.value > Probabilidad) return;
            Empezar(b);
            return;
        }

        // Barco perdido (cambiado, hundido o en tierra) o perfil Bajo: se quitan sin más
        if (bajo || barco == null || barco != b || !enSuBarco || vida == null || vida.Hundido) { Terminar(); return; }

        tFase -= dt;
        switch (fase)
        {
            case Fase.Llegar:
                if (tFase <= 0f) { fase = Fase.Acompanar; tFase = TiempoCompania * Random.Range(0.8f, 1.2f); }
                break;
            case Fase.Acompanar:
                tTierra -= dt;
                bool tierra = false;
                if (tTierra <= 0f) { tTierra = 1f; tierra = CercaDeTierra(); }   // una vez por segundo basta
                if (tormenta)
                {
                    fase = Fase.Irse; tFase = TiempoLlegar;
                    Notificaciones.Mostrar("Se acerca la tormenta: los delfines se sumergen y se van", Notificaciones.Tipo.Info, 3f, null, "delfines");
                }
                else if (tFase <= 0f || kraken || CicloDia.EsDeNoche || vel < VelocidadMinima * 0.6f || tierra)
                { fase = Fase.Irse; tFase = TiempoLlegar; }
                break;
            case Fase.Irse:
                if (tFase <= 0f) { Terminar(); return; }
                break;
        }
        Mover(dt, vel);
    }

    void Empezar(ControlBarco b)
    {
        barco = b;
        if (CercaDeTierra()) { barco = null; return; }   // pegado a la costa no se acercan
        int cuantos = PerfilGrafico.Actual == PerfilGrafico.Nivel.Medio ? Random.Range(2, 4) : Random.Range(2, 5);
        for (int i = 0; i < cuantos; i++) manada.Add(Nuevo(i));
        fase = Fase.Llegar;
        tFase = TiempoLlegar;
        // Los marineros los toman por buena señal: sube un poco la moral (una vez por manada)
        Tripulacion tr = Tripulacion.Mia;
        if (tr != null && tr.marineros > 0)
        {
            tr.moral = Mathf.Min(100f, tr.moral + AnimoTripulacion);
            Notificaciones.Mostrar("Unos delfines acompañan tu barco: los marineros dicen que traen buena suerte (moral +" + Mathf.RoundToInt(AnimoTripulacion) + ")", Notificaciones.Tipo.Info, 4f, null, "delfines");
        }
        else
            Notificaciones.Mostrar("Unos delfines acompañan tu barco: dicen que traen buena suerte", Notificaciones.Tipo.Info, 4f, null, "delfines");
    }

    // Un cañonazo cerca los espanta: se sumergen y se van (lo llama Canones en cada disparo)
    public static void Estruendo(Vector3 donde)
    {
        Delfines d = I;
        if (d == null || d.barco == null || (d.fase != Fase.Llegar && d.fase != Fase.Acompanar)) return;
        if ((donde - d.barco.transform.position).sqrMagnitude > RadioEspanto * RadioEspanto) return;
        // Si aún estaban llegando, se van desde donde iban (sin saltar de sitio)
        d.tFase = d.fase == Fase.Llegar ? Mathf.Clamp(TiempoLlegar - d.tFase, 0f, TiempoLlegar) : TiempoLlegar;
        d.fase = Fase.Irse;
        Notificaciones.Mostrar("Los cañonazos espantan a los delfines", Notificaciones.Tipo.Info, 3f, null, "delfines");
    }

    void Terminar()
    {
        Quitar();
        fase = Fase.Nada;
        barco = null;
        tChequeo = CadaChequeo * Random.Range(2f, 4f);   // tardan en volver a aparecer
    }

    void Quitar()
    {
        foreach (Delfin d in manada) if (d.t != null) Destroy(d.t.gameObject);
        manada.Clear();
    }

    // ¿Hay roca o isla cerca de la proa o de los costados? (ignora el propio barco y lo hundido hondo)
    bool CercaDeTierra()
    {
        if (barco == null) return true;
        Vector3 c = barco.transform.position;
        float agua = Olas.Altura(c);
        Vector3 fw = Plano(barco.transform.forward), lado = Vector3.Cross(Vector3.up, fw);
        Vector3[] puntos = { c + fw * 20f, c + lado * 14f, c - lado * 14f };
        foreach (Vector3 q in puntos)
        {
            Vector3 r = new Vector3(q.x, agua, q.z);
            foreach (Collider col in Physics.OverlapSphere(r, LibreDeTierra, ~0, QueryTriggerInteraction.Ignore))
            {
                if (col.attachedRigidbody != null || col is CharacterController) continue;   // barcos, barriles, gente
                if (col.transform.IsChildOf(barco.transform)) continue;
                // Lo que queda hundido bien hondo (cascos de pecios, rocas del fondo) no estorba:
                // los delfines nadan a pocos metros de la superficie y pasan por encima
                if (col.bounds.max.y < agua - FondoLibre) continue;
                return true;   // lo que no se mueve es tierra, roca o muelle
            }
        }
        return false;
    }

    static Vector3 Plano(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward; }

    // ---------- Nadar y saltar ----------
    void Mover(float dt, float vel)
    {
        Vector3 c = barco.transform.position;
        Vector3 fw = Plano(barco.transform.forward), lado = Vector3.Cross(Vector3.up, fw);
        // Al llegar vienen desde atrás; al irse se abren hacia afuera y se quedan atrás
        float k = fase == Fase.Llegar ? 1f - tFase / TiempoLlegar : fase == Fase.Irse ? tFase / TiempoLlegar : 1f;
        k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
        float ritmo = Mathf.Clamp(vel / 6f, 0.7f, 1.5f);   // más rápido el barco, más seguido saltan
        for (int i = 0; i < manada.Count; i++)
        {
            Delfin d = manada[i];
            Vector3 rel = d.sitio;
            float abrir = fase == Fase.Irse ? (1f - k) * 10f * Mathf.Sign(rel.x) : 0f;
            Vector3 suelto = new Vector3(rel.x * 1.6f + abrir, 0f, -25f);
            Vector3 aqui = Vector3.Lerp(suelto, rel, k);
            // Un vaivén suave para que no vayan clavados al barco
            aqui.x += Mathf.Sin(Time.time * 0.5f + d.fase * 3f) * 1.2f;
            aqui.z += Mathf.Sin(Time.time * 0.37f + d.fase * 5f) * 1.5f;
            Vector3 pos = c + lado * aqui.x + fw * aqui.z;

            // El salto: la mayor parte del ciclo nadan bajo la superficie y al final saltan en un arco
            d.fase += dt * ritmo / d.periodo;
            if (d.fase > 1f) d.fase -= 1f;
            const float inicioSalto = 0.62f;
            float agua = Olas.Altura(pos);
            float y, pendiente;
            if (d.fase < inicioSalto)
            {
                float s = d.fase / inicioSalto;
                y = -0.7f - Mathf.Sin(s * Mathf.PI) * 0.5f;           // bajan un poco y vuelven a subir
                pendiente = -Mathf.Cos(s * Mathf.PI) * 0.25f;
            }
            else
            {
                float s = (d.fase - inicioSalto) / (1f - inicioSalto);  // 0 a 1 dentro del salto
                y = -0.7f + Mathf.Sin(s * Mathf.PI) * (d.alto + 0.7f);
                pendiente = Mathf.Cos(s * Mathf.PI) * 0.9f;
            }
            if (fase == Fase.Irse) y -= (1f - k) * 3f;                // al irse se sumergen
            pos.y = agua + y;
            d.t.position = pos;
            d.t.rotation = Quaternion.LookRotation(fw + Vector3.up * pendiente, Vector3.up);

            bool fuera = y > 0.1f;
            if (fuera != d.fuera && Random.value < 0.7f)
                SonidosMundo.Uno("chapuzon", new Vector3(pos.x, agua, pos.z), fuera ? 0.25f : 0.35f, Random.Range(1.2f, 1.5f), 30f, 0.1f);
            d.fuera = fuera;
        }
    }

    // ---------- Armar ----------
    Delfin Nuevo(int i)
    {
        if (malla == null) malla = MallaDelfin();
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Delfin", color = new Color(0.42f, 0.48f, 0.55f), enableInstancing = true };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.75f);   // piel mojada que brilla
        }
        var g = new GameObject("Delfin");
        g.transform.SetParent(transform, false);
        g.transform.localScale = Vector3.one * Random.Range(0.85f, 1.1f);
        g.AddComponent<MeshFilter>().sharedMesh = malla;
        var r = g.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = PerfilGrafico.Actual == PerfilGrafico.Nivel.Alto
            ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        // Se reparten a los dos lados de la proa, unos más adelante que otros
        float lado = i % 2 == 0 ? 1f : -1f;
        return new Delfin
        {
            t = g.transform,
            sitio = new Vector3(lado * Random.Range(5.5f, 9f), 0f, Random.Range(6f, 16f)),
            periodo = Random.Range(2.6f, 3.8f),
            fase = Random.value,
            alto = Random.Range(0.8f, 1.6f),
        };
    }

    // Un delfín sencillo de unos 2,2 m: cuerpo en rombo alargado (mira hacia +Z), hocico, aleta dorsal y cola horizontal
    static Mesh MallaDelfin()
    {
        const float an = 0.28f, al = 0.3f;
        var v = new Vector3[]
        {
            new Vector3(0f, -0.05f, 1.15f),                                 // 0 punta del hocico
            new Vector3(0f, 0.12f, 0.8f),                                   // 1 frente (melón)
            new Vector3(an, 0f, 0.25f), new Vector3(0f, al, 0.2f),          // 2, 3 costado y lomo
            new Vector3(-an, 0f, 0.25f), new Vector3(0f, -al * 0.8f, 0.25f),// 4, 5 otro costado y panza
            new Vector3(0f, 0.02f, -0.85f),                                 // 6 donde nace la cola
            // Aleta dorsal (dos caras con sus propios vértices)
            new Vector3(0f, al - 0.02f, 0.15f), new Vector3(0f, al + 0.3f, -0.2f), new Vector3(0f, al - 0.05f, -0.3f),   // 7, 8, 9
            new Vector3(0f, al - 0.02f, 0.15f), new Vector3(0f, al + 0.3f, -0.2f), new Vector3(0f, al - 0.05f, -0.3f),   // 10, 11, 12
            // Cola horizontal (dos caras)
            new Vector3(0f, 0.02f, -0.8f), new Vector3(0.38f, 0.02f, -1.1f), new Vector3(-0.38f, 0.02f, -1.1f),          // 13, 14, 15
            new Vector3(0f, 0.02f, -0.8f), new Vector3(0.38f, 0.02f, -1.1f), new Vector3(-0.38f, 0.02f, -1.1f),          // 16, 17, 18
        };
        var tri = new int[]
        {
            0, 2, 1,  0, 1, 4,  0, 5, 2,  0, 4, 5,   // hocico
            1, 2, 3,  1, 3, 4,                       // frente al lomo
            2, 6, 3,  3, 6, 4,  4, 6, 5,  5, 6, 2,   // cuerpo hasta la cola
            7, 8, 9,  10, 12, 11,                    // aleta dorsal
            13, 15, 14,  16, 17, 18,                 // cola
        };
        var m = new Mesh { name = "Delfin", vertices = v, triangles = tri };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
