using System.Collections.Generic;
using UnityEngine;

// Peces: mientras buceas, unos cardúmenes nadan a tu alrededor. Si hay un pecio cerca, se juntan sobre su casco.
// Nadan en círculos, dan vueltas sin rumbo y huyen si te les acercas mucho.
// Solo existen mientras tienes la cabeza bajo el agua (unos segundos después de salir se quitan).
// En el perfil gráfico Bajo no hay peces; en Medio hay menos y más chicos los cardúmenes.
public class Peces : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() { if (I == null) new GameObject("Peces").AddComponent<Peces>(); }

    public static Peces I { get; private set; }

    const float DistanciaPecio = 70f;     // un pecio a menos de esto atrae a un cardumen
    const float RadioVagar = 9f;          // cuánto se alejan de su sitio al dar vueltas
    const float DistanciaPerder = 40f;    // más lejos que esto, el cardumen se vuelve a poner cerca de ti
    const float DistanciaSusto = 4.5f;    // más cerca que esto, huyen
    const float TiempoFuera = 5f;         // segundos fuera del agua antes de quitarlos

    class Pez { public Transform t; public float radio, angulo, giro, alto, fase; public Vector3 antes; }
    class Cardumen
    {
        public Transform raiz;            // el centro del cardumen (los peces son sus hijos)
        public Vector3 sitio, destino;    // el lugar donde viven y hacia dónde nadan ahora
        public float velocidad, tHuir;
        public readonly List<Pez> peces = new List<Pez>();
    }

    readonly List<Cardumen> cardumenes = new List<Cardumen>();
    static Mesh malla;
    static Material[] materiales;
    float tFuera;

    void Awake() { I = this; OrigenFlotante.AlMover += Correr; }
    void OnDestroy() { if (I == this) I = null; OrigenFlotante.AlMover -= Correr; Quitar(); }
    // Los objetos se corren solos (son del mundo); los puntos guardados hay que correrlos a mano.
    // También la última posición de cada pez: si no, al correrse el mundo creen que nadaron 1 km y giran de golpe.
    void Correr(Vector3 c)
    {
        foreach (Cardumen k in cardumenes)
        {
            k.sitio -= c; k.destino -= c;
            foreach (Pez f in k.peces) f.antes -= c;
        }
    }

    void Update()
    {
        Personaje p = Personaje.Instancia;
        int cuantos = CardumenesSegunPerfil(out int porCardumen);
        bool abajo = p != null && p.Buceando && p.transform.position.y + 1.5f < Olas.Altura(p.transform.position);
        if (!abajo || cuantos == 0)
        {
            tFuera += Time.deltaTime;
            if ((tFuera > TiempoFuera || cuantos == 0) && cardumenes.Count > 0) Quitar();
            return;
        }
        tFuera = 0f;
        Vector3 yo = p.transform.position;
        while (cardumenes.Count > cuantos) { Destroy(cardumenes[cardumenes.Count - 1].raiz.gameObject); cardumenes.RemoveAt(cardumenes.Count - 1); }
        while (cardumenes.Count < cuantos) { var k = Nuevo(porCardumen); Ubicar(k, yo, cardumenes.Count == 0); cardumenes.Add(k); }

        float dt = Time.deltaTime;
        for (int i = 0; i < cardumenes.Count; i++)
        {
            Cardumen k = cardumenes[i];
            Vector3 c = k.raiz.position;
            if ((c - yo).sqrMagnitude > DistanciaPerder * DistanciaPerder) { Ubicar(k, yo, i == 0); continue; }
            Mover(k, yo, dt);
        }
    }

    static int CardumenesSegunPerfil(out int porCardumen)
    {
        switch (PerfilGrafico.Actual)
        {
            case PerfilGrafico.Nivel.Bajo: porCardumen = 0; return 0;
            case PerfilGrafico.Nivel.Medio: porCardumen = 6; return 2;
            default: porCardumen = 10; return 3;
        }
    }

    void Quitar()
    {
        foreach (Cardumen k in cardumenes) if (k.raiz != null) Destroy(k.raiz.gameObject);
        cardumenes.Clear();
    }

    // ---------- Dónde viven ----------
    // El primero se va al pecio más cercano (si hay uno); los demás, a unos metros de ti, a tu misma hondura más o menos.
    void Ubicar(Cardumen k, Vector3 yo, bool buscarPecio)
    {
        Vector3 sitio = Vector3.zero;
        bool hay = false;
        if (buscarPecio)
        {
            float mejor = DistanciaPecio * DistanciaPecio;
            foreach (Pecios.Pecio pe in Pecios.Todos)
            {
                Vector3 d = pe.pos - yo; d.y = 0f;
                if (d.sqrMagnitude < mejor) { mejor = d.sqrMagnitude; sitio = Pecios.PosCofre(pe) + Vector3.up * 3f; hay = true; }
            }
        }
        if (!hay)
        {
            for (int intento = 0; intento < 6; intento++)
            {
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(10f, 20f);
                sitio = yo + new Vector3(r.x, Random.Range(-3f, 3f), r.y);
                if (!Physics.CheckSphere(sitio, 1.5f, ~0, QueryTriggerInteraction.Ignore)) break;   // que no quede dentro de una roca o isla
            }
        }
        float agua = Olas.Altura(sitio);
        sitio.y = Mathf.Clamp(sitio.y, agua - Buceo.ProfundidadMaxima + 1f, agua - 2f);
        k.sitio = sitio;
        k.raiz.position = sitio;
        k.destino = sitio;
        k.tHuir = 0f;
        foreach (Pez f in k.peces) f.antes = f.t.position;
    }

    // ---------- Nadar ----------
    void Mover(Cardumen k, Vector3 yo, float dt)
    {
        Vector3 c = k.raiz.position;
        Vector3 lejos = c - yo;
        k.tHuir -= dt;
        if (lejos.sqrMagnitude < DistanciaSusto * DistanciaSusto && k.tHuir <= 0f)
        {
            // Susto: se van rápido en la dirección contraria a ti
            Vector3 huir = lejos.sqrMagnitude > 0.01f ? lejos.normalized : Random.onUnitSphere;
            huir.y *= 0.3f;
            k.destino = c + huir.normalized * 10f;
            k.tHuir = 2.5f;
        }
        else if ((k.destino - c).sqrMagnitude < 1f)
        {
            Vector3 r = Random.insideUnitSphere * RadioVagar; r.y *= 0.3f;
            Vector3 d = k.sitio + r;
            if (!Physics.CheckSphere(d, 1f, ~0, QueryTriggerInteraction.Ignore)) k.destino = d;
        }
        float agua = Olas.Altura(k.destino);
        k.destino.y = Mathf.Min(k.destino.y, agua - 1.5f);   // nunca se salen del agua
        float vel = k.tHuir > 0f ? 4.5f : k.velocidad;
        k.raiz.position = Vector3.MoveTowards(c, k.destino, vel * dt);

        float t = Time.time;
        float apuro = k.tHuir > 0f ? 2.5f : 1f;   // asustados mueven más rápido la cola y se apiñan
        foreach (Pez f in k.peces)
        {
            f.angulo += f.giro * apuro * dt;
            float radio = f.radio * (k.tHuir > 0f ? 0.6f : 1f);
            Vector3 local = new Vector3(Mathf.Cos(f.angulo) * radio, f.alto + Mathf.Sin(t * 0.7f + f.fase) * 0.25f, Mathf.Sin(f.angulo) * radio);
            f.t.localPosition = Vector3.Lerp(f.t.localPosition, local, 1f - Mathf.Exp(-4f * dt));
            Vector3 p = f.t.position;
            Vector3 mov = p - f.antes;
            f.antes = p;
            if (mov.sqrMagnitude > 1e-6f)
            {
                Quaternion mira = Quaternion.LookRotation(mov, Vector3.up);
                // Coletazo: un vaivén pequeño de lado a lado
                mira *= Quaternion.Euler(0f, Mathf.Sin(t * 9f * apuro + f.fase) * 12f, 0f);
                f.t.rotation = Quaternion.Slerp(f.t.rotation, mira, 1f - Mathf.Exp(-8f * dt));
            }
        }
    }

    // ---------- Armar ----------
    Cardumen Nuevo(int cuantos)
    {
        if (malla == null) malla = MallaPez();
        if (materiales == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            Color[] colores = { new Color(0.55f, 0.62f, 0.68f), new Color(0.85f, 0.65f, 0.2f), new Color(0.25f, 0.45f, 0.75f) };
            materiales = new Material[colores.Length];
            for (int i = 0; i < colores.Length; i++)
            {
                materiales[i] = new Material(sh) { name = "Pez", color = colores[i], enableInstancing = true };
                if (materiales[i].HasProperty("_Smoothness")) materiales[i].SetFloat("_Smoothness", 0.7f);   // escamas que brillan
            }
        }
        var k = new Cardumen { velocidad = Random.Range(0.9f, 1.6f) };
        k.raiz = new GameObject("Cardumen").transform;
        k.raiz.SetParent(transform, false);
        Material m = materiales[Random.Range(0, materiales.Length)];
        float tam = Random.Range(0.8f, 1.4f);
        for (int i = 0; i < cuantos; i++)
        {
            var g = new GameObject("Pez");
            g.transform.SetParent(k.raiz, false);
            g.transform.localScale = Vector3.one * tam * Random.Range(0.85f, 1.15f);
            g.AddComponent<MeshFilter>().sharedMesh = malla;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            k.peces.Add(new Pez
            {
                t = g.transform,
                radio = Random.Range(0.6f, 2.2f),
                angulo = Random.Range(0f, Mathf.PI * 2f),
                giro = Random.Range(0.6f, 1.1f) * (Random.value < 0.85f ? 1f : -1f),   // casi todos giran hacia el mismo lado
                alto = Random.Range(-0.6f, 0.6f),
                fase = Random.Range(0f, 10f),
            });
        }
        return k;
    }

    // Un pez sencillo de unos 35 cm: cuerpo en rombo alargado (mira hacia +Z) y una cola plana
    static Mesh MallaPez()
    {
        const float an = 0.045f, al = 0.075f;
        var v = new Vector3[]
        {
            new Vector3(0f, 0f, 0.2f),                                    // 0 hocico
            new Vector3(an, 0f, 0.03f), new Vector3(0f, al, 0.03f),       // 1, 2 lomo
            new Vector3(-an, 0f, 0.03f), new Vector3(0f, -al, 0.03f),     // 3, 4 panza
            new Vector3(0f, 0f, -0.1f),                                   // 5 donde nace la cola
            // La cola va con sus propios vértices, uno por cada cara, para que la luz le dé bien de los dos lados
            new Vector3(0f, 0f, -0.1f), new Vector3(0f, 0.07f, -0.17f), new Vector3(0f, -0.07f, -0.17f),   // 6, 7, 8
            new Vector3(0f, 0f, -0.1f), new Vector3(0f, 0.07f, -0.17f), new Vector3(0f, -0.07f, -0.17f),   // 9, 10, 11
        };
        var tri = new int[]
        {
            0, 1, 2,  0, 2, 3,  0, 3, 4,  0, 4, 1,   // hocico a la mitad
            5, 2, 1,  5, 3, 2,  5, 4, 3,  5, 1, 4,   // mitad a la cola
            6, 7, 8,  9, 11, 10,                     // cola (una cara a cada lado)
        };
        var m = new Mesh { name = "Pez", vertices = v, triangles = tri };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
