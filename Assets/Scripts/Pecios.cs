using System.Collections.Generic;
using UnityEngine;

// Pecios: todo barco que se hunde cerca de ti queda en el mar para siempre. Se ve el palo roto asomando del agua
// (con su verga y jirones de vela) y queda marcado en la carta. Con el tiempo, las rutas de combate se vuelven cementerios.
// Se guardan con la partida (hasta 300; si hay más, se olvidan los más viejos).
public class Pecios : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Pecios").AddComponent<Pecios>(); }

    [System.Serializable]
    public class Pecio { public string nombre; public Vector3 pos; public float largo, rumbo; public int dia; public bool saqueado, rumor; }   // rumor: te lo contó un mercader

    // ---------- Bajo el agua (buceo) ----------
    // El casco descansa en el fondo, más hondo cuanto más grande era el barco; el cofre va sobre su cubierta.
    public static float Profundidad(Pecio p) => Mathf.Min(Buceo.ProfundidadMaxima - 2f, 9f + Mathf.Clamp(p.largo, 4f, 60f) * 0.25f);
    // El casco queda escorado y cabeceado: el cofre se apoya sobre su cubierta inclinada (antes, en los barcos grandes,
    // quedaba enterrado dentro del casco porque no se tenía en cuenta la inclinación).
    static readonly Quaternion RotCasco = Quaternion.Euler(4f, 0f, 18f);
    // Posición y giro del cofre dentro del pecio (relativos a la raíz del pecio, que gira con el rumbo)
    static Vector3 CofreLocal(Pecio p)
    {
        float k = Mathf.Clamp(p.largo / 30f, 0.5f, 1.6f);
        return new Vector3(0f, -Profundidad(p), 0f) + RotCasco * new Vector3(0f, 1.6f * k + 0.35f, -0.2f * p.largo);
    }
    public static Vector3 PosCofre(Pecio p) => p.pos + Quaternion.Euler(0f, p.rumbo, 0f) * CofreLocal(p);
    // Vuelve a armar un pecio (por ejemplo al vaciar su cofre)
    public static void Rearmar(Pecio p) { if (I == null) return; I.Quitar(p); }

    public static Pecios I { get; private set; }
    public static readonly List<Pecio> Todos = new List<Pecio>();
    const int Maximo = 300;
    const float DistanciaVer = 600f;    // se arman los restos visibles a menos de esto
    const float DistanciaTestigo = 700f; // solo se recuerdan los que hundiste o viste hundirse

    readonly Dictionary<Pecio, GameObject> visibles = new Dictionary<Pecio, GameObject>();
    static Material madera, vela;
    float tRevisar;

    void Awake() { I = this; OrigenFlotante.AlMover += Correr; }
    void Correr(Vector3 c) { foreach (Pecio p in Todos) p.pos -= c; }   // los restos visibles se mueven solos (son objetos del mundo)

    void OnDestroy()
    {
        if (I == this) I = null;
        OrigenFlotante.AlMover -= Correr;
        foreach (var kv in visibles) if (kv.Value != null) Destroy(kv.Value);
        visibles.Clear();
    }

    // Lo llama VidaBarco al hundirse un barco
    public static void Registrar(GameObject barco, float largo)
    {
        Personaje p = Personaje.Instancia;
        if (barco == null || p == null) return;
        Vector3 pos = barco.transform.position;
        if (Vector3.Distance(p.transform.position, pos) > DistanciaTestigo) return;
        string nombre = barco.name.Replace("(Clone)", "").Trim();
        Todos.Add(new Pecio { nombre = nombre, pos = new Vector3(pos.x, 0f, pos.z), largo = Mathf.Max(4f, largo), rumbo = barco.transform.eulerAngles.y, dia = 0 });
        while (Todos.Count > Maximo) { Pecio viejo = Todos[0]; Todos.RemoveAt(0); I?.Quitar(viejo); }
        Notificaciones.Mostrar("Pecio de " + nombre + ": quedó marcado en tu carta", Notificaciones.Tipo.Descubrimiento, 4f, "barco");
    }

    // ---------- Rumores (los cuenta el mercader) ----------
    // Un pecio que nadie vio hundirse: se agrega donde dice el rumor, con su cofre intacto.
    public static Pecio PecioDeRumor => Todos.Find(x => x.rumor && !x.saqueado);
    public static Pecio AgregarRumor(string nombre, Vector3 pos, float largo, float rumbo)
    {
        var pe = new Pecio { nombre = nombre, pos = new Vector3(pos.x, 0f, pos.z), largo = largo, rumbo = rumbo, rumor = true };
        Todos.Add(pe);
        while (Todos.Count > Maximo) { Pecio viejo = Todos[0]; Todos.RemoveAt(0); I?.Quitar(viejo); }
        return pe;
    }

    // Un sitio en mar abierto para el pecio del rumor, a 700–1500 m de "desde".
    // Va en una esquina de las celdas del mundo: las islas generadas siempre quedan a más de 60 m del borde de su celda,
    // así que ahí nunca hay tierra. Además se revisa contra las islas cargadas (las de la escena incluidas).
    public static bool SitioParaRumor(Vector3 desde, System.Random rnd, out Vector3 sitio)
    {
        float celda = MundoInfinito.Instancia != null ? MundoInfinito.Instancia.tamanoCelda : 600f;
        Vector3 m = OrigenFlotante.AMundo(desde);
        for (int intento = 0; intento < 40; intento++)
        {
            float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
            float dist = 700f + (float)rnd.NextDouble() * 800f;
            Vector3 q = m + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * dist;
            q = new Vector3(Mathf.Round(q.x / celda) * celda, 0f, Mathf.Round(q.z / celda) * celda);
            Vector3 l = OrigenFlotante.ALocal(q); l.y = 0f;
            Vector3 d0 = l - desde; d0.y = 0f;
            if (d0.magnitude < 450f) continue;   // que haya que navegar un poco
            bool libre = true;
            foreach (Isla i in Isla.Todas)
            {
                if (i == null) continue;
                if (new Vector2(l.x - i.cx, l.z - i.cz).magnitude < i.orilla + 90f) { libre = false; break; }
            }
            if (libre) foreach (Pecio pe in Todos) if ((pe.pos - l).sqrMagnitude < 80f * 80f) { libre = false; break; }
            if (!libre) continue;
            sitio = l;
            return true;
        }
        sitio = Vector3.zero;
        return false;
    }

    // Al cargar la partida
    public static void Fijar(List<Pecio> lista)
    {
        I?.QuitarTodos();
        Todos.Clear();
        if (lista != null) foreach (Pecio p in lista) { p.pos = OrigenFlotante.ALocal(p.pos); Todos.Add(p); }
    }

    void QuitarTodos() { foreach (var kv in visibles) if (kv.Value != null) Destroy(kv.Value); visibles.Clear(); }
    void Quitar(Pecio p) { if (visibles.TryGetValue(p, out GameObject g)) { if (g != null) Destroy(g); visibles.Remove(p); } }

    void Update()
    {
        tRevisar -= Time.deltaTime;
        if (tRevisar > 0f) return;
        tRevisar = 1f;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 c = cam.transform.position; c.y = 0f;
        foreach (Pecio p in Todos)
        {
            bool cerca = (p.pos - c).sqrMagnitude < DistanciaVer * DistanciaVer;
            bool hay = visibles.TryGetValue(p, out GameObject g) && g != null;
            if (cerca && !hay) visibles[p] = Armar(p);
            else if (!cerca && hay) { Destroy(g); visibles.Remove(p); }
        }
    }

    // Lo que asoma del agua: el palo mayor roto e inclinado, una verga caída y jirones de vela
    GameObject Armar(Pecio p)
    {
        if (madera == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            madera = new Material(sh) { name = "Madera de pecio", color = new Color(0.16f, 0.11f, 0.07f) };
            vela = new Material(sh) { name = "Vela podrida", color = new Color(0.42f, 0.38f, 0.30f) };
            if (vela.HasProperty("_Cull")) vela.SetFloat("_Cull", 0f);   // jirones finos: se ven de los dos lados
        }
        float k = Mathf.Clamp(p.largo / 30f, 0.5f, 1.6f);   // barcos grandes, palos más gruesos
        var raiz = new GameObject("Pecio de " + p.nombre);
        raiz.transform.SetPositionAndRotation(p.pos, Quaternion.Euler(0f, p.rumbo, 0f));
        var semilla = new System.Random(p.pos.GetHashCode());
        float inclina = 12f + (float)semilla.NextDouble() * 22f;

        var palo = Pieza(PrimitiveType.Cylinder, "Palo roto", raiz.transform, madera);
        palo.localScale = new Vector3(0.45f * k, 6f * k, 0.45f * k);   // un cilindro mide 2: 12 m de palo
        palo.localRotation = Quaternion.Euler(inclina, 0f, 8f);
        palo.localPosition = palo.localRotation * new Vector3(0f, -2f * k, 0f);   // la mayor parte bajo el agua

        Vector3 punta = palo.localPosition + palo.localRotation * new Vector3(0f, 6f * k, 0f);
        var verga = Pieza(PrimitiveType.Cylinder, "Verga caída", raiz.transform, madera);
        verga.localScale = new Vector3(0.22f * k, 2.6f * k, 0.22f * k);
        verga.localRotation = Quaternion.Euler(inclina, 0f, 8f) * Quaternion.Euler(0f, 0f, 70f);
        verga.localPosition = punta - palo.localRotation * new Vector3(0f, 1.2f * k, 0f);

        for (int i = 0; i < 2; i++)
        {
            var jiron = Pieza(PrimitiveType.Quad, "Jirón de vela", raiz.transform, vela);
            jiron.localScale = new Vector3((1.2f + i * 0.6f) * k, (1.6f - i * 0.5f) * k, 1f);
            jiron.localRotation = verga.localRotation * Quaternion.Euler(0f, 90f, 90f + i * 25f);
            jiron.localPosition = verga.localPosition + palo.localRotation * new Vector3((i == 0 ? 0.6f : -0.9f) * k, -0.9f * k, 0.1f);
        }
        ArmarFondo(p, raiz.transform, k);
        return raiz;
    }

    static Material maderaFondo, cofreMat, oroMat;
    // El casco hundido en el fondo, escorado, con el cofre sobre la cubierta (si nadie lo ha vaciado)
    void ArmarFondo(Pecio p, Transform raiz, float k)
    {
        if (maderaFondo == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            maderaFondo = new Material(sh) { name = "Casco hundido", color = new Color(0.10f, 0.12f, 0.10f) };
            cofreMat = new Material(sh) { name = "Cofre", color = new Color(0.30f, 0.19f, 0.09f) };
            oroMat = new Material(sh) { name = "Oro del cofre", color = new Color(0.95f, 0.76f, 0.25f) };
            if (oroMat.HasProperty("_EmissionColor")) { oroMat.EnableKeyword("_EMISSION"); oroMat.SetColor("_EmissionColor", new Color(0.6f, 0.45f, 0.1f)); }
        }
        float prof = Profundidad(p);
        float largo = Mathf.Max(4f, p.largo) * 0.85f;
        var casco = Pieza(PrimitiveType.Cube, "Casco hundido", raiz, maderaFondo);
        casco.localScale = new Vector3(largo * 0.28f, 3.2f * k, largo);
        casco.localPosition = new Vector3(0f, -prof, 0f);
        casco.localRotation = RotCasco;   // escorado sobre la arena
        // Caja simple para que el buzo no atraviese el casco (puede pararse en la cubierta junto al cofre).
        // Está a más de 9 m de hondo: los barcos a flote nunca la tocan.
        casco.gameObject.AddComponent<BoxCollider>();
        for (int i = -1; i <= 1; i += 2)
        {
            var tabla = Pieza(PrimitiveType.Cube, "Tablón suelto", raiz, maderaFondo);
            tabla.localScale = new Vector3(0.3f, 0.12f, largo * 0.35f);
            tabla.localPosition = new Vector3(i * largo * 0.25f, -prof - 1.4f * k, i * largo * 0.3f);
            tabla.localRotation = Quaternion.Euler(0f, 25f * i, 6f);
        }
        if (p.saqueado) return;
        Vector3 c = CofreLocal(p);   // ya inclinado como la cubierta del casco
        var cofre = Pieza(PrimitiveType.Cube, "Cofre", raiz, cofreMat);
        cofre.localScale = new Vector3(1.1f, 0.7f, 0.75f);
        cofre.localPosition = c;
        cofre.localRotation = RotCasco;
        var oro = Pieza(PrimitiveType.Sphere, "Brillo del oro", raiz, oroMat);
        oro.localScale = new Vector3(0.8f, 0.25f, 0.5f);
        oro.localPosition = c + RotCasco * Vector3.up * 0.38f;
        oro.localRotation = RotCasco;
    }

    static Transform Pieza(PrimitiveType tipo, string nombre, Transform padre, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(tipo);
        g.name = nombre;
        Object.Destroy(g.GetComponent<Collider>());   // solo se ven: no estorban al navegar
        g.transform.SetParent(padre, false);
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return g.transform;
    }
}
