using System.Collections.Generic;
using UnityEngine;

// Mundo infinito: el mar está dividido en celdas cuadradas. Al navegar, se crean las islas
// de las celdas cercanas y se quitan las lejanas. Cada celda sale siempre igual (misma semilla),
// así que si vuelves a un lugar, sus islas siguen ahí.
// Las islas de la escena (la inicial, la grande y la pequeña) se quedan; las nuevas nunca se les montan encima.
public class MundoInfinito : MonoBehaviour
{
    public static MundoInfinito Instancia { get; private set; }

    public GeneradorIsla.Materiales materiales;

    [Header("Barcos enemigos")]
    public Astillero.Materiales materialesEnemigo;
    public Material maderaBalsa, lonaBalsa, tripulante, espada;
    [Tooltip("Cerca del inicio no aparecen enemigos (metros).")]
    public float zonaSegura = 450f;
    [Tooltip("Cada tantos metros desde el inicio, los enemigos pueden ser un molde más grande.")]
    public float metrosPorMolde = 500f;

    [Tooltip("Los enemigos más lejos que esto se duermen para que el juego no se ponga lento (metros).")]
    public float distanciaDespierto = 900f;
    float tDormir;

    public int EnemigosCreados { get; private set; }
    int zonaAnterior = -1;
    [Tooltip("Semilla del mundo: cambia todas las islas.")]
    public int semilla = 1717;
    [Tooltip("Lado de cada celda en metros.")]
    public float tamanoCelda = 600f;
    [Tooltip("Celdas alrededor del personaje que se mantienen creadas.")]
    public int radioCeldas = 2;

    readonly Dictionary<Vector2Int, List<GameObject>> celdas = new Dictionary<Vector2Int, List<GameObject>>();

    // Celdas cuyo pirata ya hundiste, capturaste o se fue persiguiéndote: al volver no aparece otro (se guarda con la partida)
    public static readonly HashSet<Vector2Int> Limpias = new HashSet<Vector2Int>();
    readonly Dictionary<GameObject, Vector2Int> celdaDe = new Dictionary<GameObject, Vector2Int>();
    // Piratas que siguieron fuera de su celda (te persiguen); se quitan si quedan muy lejos
    readonly List<GameObject> sueltos = new List<GameObject>();
    readonly List<Vector2Int> pendientes = new List<Vector2Int>();
    readonly List<(Vector2Int celda, List<(Vector3 pos, float orilla)> islas)> enemigosPendientes = new List<(Vector2Int, List<(Vector3, float)>)>();
    Vector2Int celdaActual = new Vector2Int(int.MinValue, int.MinValue);

    public int IslasCreadas { get; private set; }

    // Para el bot de prueba: cuánto tardó lo más lento de armar (un cuadro entero se va en eso)
    public static float PeorCeldaMs, PeorBarcoMs;
    readonly System.Diagnostics.Stopwatch reloj = new System.Diagnostics.Stopwatch();

    void Awake() => Instancia = this;

    // Las celdas son del mundo "de verdad": se suma lo que corrió el origen flotante
    public Vector2Int Celda(Vector3 p) { p = OrigenFlotante.AMundo(p); return new Vector2Int(Mathf.FloorToInt(p.x / tamanoCelda), Mathf.FloorToInt(p.z / tamanoCelda)); }

    void Update()
    {
        Personaje p = Personaje.Instancia;
        if (p == null) return;
        Vector3 foco = p.transform.position;
        Vector2Int c = Celda(foco);

        if (c != celdaActual)
        {
            celdaActual = c;
            // Pedir las celdas cercanas que falten, las más cercanas primero
            pendientes.Clear();
            for (int dx = -radioCeldas; dx <= radioCeldas; dx++)
            for (int dz = -radioCeldas; dz <= radioCeldas; dz++)
            {
                Vector2Int k = new Vector2Int(c.x + dx, c.y + dz);
                if (!celdas.ContainsKey(k)) pendientes.Add(k);
            }
            pendientes.Sort((a, b) => (a - c).sqrMagnitude.CompareTo((b - c).sqrMagnitude));

            // Quitar las que quedaron lejos (una celda de margen para no crear y borrar en la frontera)
            var quitar = new List<Vector2Int>();
            foreach (var kv in celdas)
                if (Mathf.Abs(kv.Key.x - c.x) > radioCeldas + 1 || Mathf.Abs(kv.Key.y - c.y) > radioCeldas + 1) quitar.Add(kv.Key);
            foreach (Vector2Int k in quitar)
            {
                foreach (GameObject g in celdas[k])
                {
                    if (g == null) continue;
                    // Un barco en el que vas, uno que capturaste o uno que te persigue en combate no desaparece
                    ControlBarco cb = g.GetComponent<ControlBarco>();
                    IABarco ia = g.GetComponent<IABarco>();
                    bool tuyo = cb != null && (p.barco == cb || p.BarcoActual == cb);
                    bool capturado = ia != null && ia.Capturado;
                    bool enCombate = ia != null && !capturado && (ia.EstadoTexto == "Atacando" || ia.EstadoTexto == "Abordando" || ia.EstadoTexto == "¡Abordaje!")
                                     && (g.transform.position - foco).sqrMagnitude < 700f * 700f;
                    if (tuyo || capturado || enCombate)
                    {
                        g.transform.SetParent(null, true);
                        if (!g.activeSelf) g.SetActive(true);
                        if (ia != null) Limpias.Add(k);   // ese pirata ya no está en su celda
                        if (enCombate) sueltos.Add(g);
                        celdaDe.Remove(g);
                        continue;
                    }
                    celdaDe.Remove(g);
                    Destroy(g);
                }
                celdas.Remove(k);
            }
        }

        // Aviso al cambiar de zona de peligro (cada 800 m desde el inicio)
        Vector3 focoMundo = OrigenFlotante.AMundo(foco);
        int zona = Mathf.FloorToInt(new Vector2(focoMundo.x, focoMundo.z).magnitude / 800f);
        if (zonaAnterior >= 0 && zona != zonaAnterior)
            p.Avisar(zona > zonaAnterior ? "Aguas más peligrosas (zona " + zona + "): barcos más grandes y mejor armados"
                                         : "Aguas más tranquilas (zona " + zona + ")");
        zonaAnterior = zona;

        // Los barcos enemigos lejanos se duermen (sin física ni IA) y despiertan al acercarte
        tDormir -= Time.deltaTime;
        if (tDormir <= 0f)
        {
            tDormir = 0.5f;
            // Pirata hundido o capturado: su celda queda limpia
            List<GameObject> borrar = null;
            foreach (var kv in celdaDe)
            {
                if (kv.Key == null) { (borrar ??= new List<GameObject>()).Add(kv.Key); continue; }
                VidaBarco v = kv.Key.GetComponent<VidaBarco>();
                IABarco ia = kv.Key.GetComponent<IABarco>();
                if ((v != null && v.Hundido) || (ia != null && ia.Capturado)) Limpias.Add(kv.Value);
            }
            if (borrar != null) foreach (GameObject g in borrar) celdaDe.Remove(g);
            Fama.LimpiarRutasPerdidas();   // ruta comprada cuyo mercante ya no está (hundido por otro o capturado lejos)
            // Perseguidores que se quedaron muy atrás
            for (int i = sueltos.Count - 1; i >= 0; i--)
            {
                GameObject g = sueltos[i];
                if (g == null) { sueltos.RemoveAt(i); continue; }
                IABarco ia = g.GetComponent<IABarco>();
                if (ia != null && ia.Capturado) { sueltos.RemoveAt(i); continue; }
                Vector3 d = g.transform.position - foco;
                if (d.x * d.x + d.z * d.z > 1500f * 1500f) { Fama.AlPerderse(ia); Destroy(g); sueltos.RemoveAt(i); }   // el buscado vuelve a su celda
            }
            foreach (var kv in celdas)
                foreach (GameObject g in kv.Value)
                {
                    if (g == null || g.GetComponent<Isla>() != null) continue;
                    Vector3 d = g.transform.position - foco;
                    float d2 = d.x * d.x + d.z * d.z;
                    if (g.activeSelf && d2 > distanciaDespierto * distanciaDespierto * 1.2f) g.SetActive(false);
                    else if (!g.activeSelf && d2 < distanciaDespierto * distanciaDespierto) g.SetActive(true);
                }
        }

        // Una sola cosa pesada por cuadro, para que no se trabe: una celda (sus islas) o un barco enemigo.
        // Un barco grande tiene miles de piezas; si se armaba junto con las islas, el juego daba un tirón.
        if (pendientes.Count > 0)
        {
            Vector2Int k = pendientes[0];
            pendientes.RemoveAt(0);
            if (!celdas.ContainsKey(k))
            {
                reloj.Restart();
                double t0 = Cronos.Ahora;
                Generar(k);
                Cronos.Anotar("celda del mundo (islas)", t0);
                PeorCeldaMs = Mathf.Max(PeorCeldaMs, (float)reloj.Elapsed.TotalMilliseconds);
            }
        }
        else if (enemigosPendientes.Count > 0 && !armando)
        {
            var (k, islasDeCelda) = enemigosPendientes[0];
            enemigosPendientes.RemoveAt(0);
            if (celdas.ContainsKey(k) && !Limpias.Contains(k))   // la celda sigue cargada
            {
                Vector2 cc = new Vector2((k.x + 0.5f) * tamanoCelda, (k.y + 0.5f) * tamanoCelda);
                StartCoroutine(ArmarEnemigo(k, new System.Random(Hash(k, 977)), cc.magnitude, islasDeCelda));
            }
        }
    }

    int Hash(Vector2Int c, int extra = 0)
    {
        unchecked
        {
            int h = semilla;
            h = h * 486187739 + c.x * 73856093;
            h = h * 486187739 + c.y * 19349663;
            h = h * 486187739 + extra * 83492791;
            return h;
        }
    }

    // Una de cada cuatro celdas lleva un mercante de la Corona en vez de un pirata (siempre la misma celda).
    // No usa las tiradas de la celda, así las islas y los piratas de siempre salen igual que antes.
    public bool EsDeCorona(Vector2Int c) => (Hash(c, 4241) & 0x7fffffff) % 100 < 25;

    // Probabilidad de que una celda traiga barco, según lo lejos que esté del inicio (menos barcos = menos carga)
    static float ProbBarco(float dist) => Mathf.Clamp(0.12f + dist / 8000f, 0.12f, 0.45f);

    // ¿Esta celda trae barco? Mismas tiradas que Generar, sin crear nada (si ya lo hundiste o capturaste, no).
    public bool TraeBarco(Vector2Int c)
    {
        Vector2 cc = new Vector2((c.x + 0.5f) * tamanoCelda, (c.y + 0.5f) * tamanoCelda);
        if (cc.magnitude <= zonaSegura || Limpias.Contains(c)) return false;
        var rnd = new System.Random(Hash(c));
        Planear(c, rnd);
        return rnd.NextDouble() < ProbBarco(cc.magnitude);
    }

    // Rumor de la Corona: la celda más cercana (entre 600 m y 3 km) por donde navega un mercante de la Corona
    // que no esté ya marcado en la carta. centro queda en las coordenadas de la escena (para la carta).
    public bool MercanteParaRumor(Vector3 desde, out Vector3 centro)
    {
        centro = Vector3.zero;
        Navegacion nav = Navegacion.Instancia;
        Vector3 m = OrigenFlotante.AMundo(desde); m.y = 0f;
        Vector2Int c0 = Celda(desde);
        int radio = Mathf.CeilToInt(3000f / tamanoCelda) + 1;
        float mejor = float.MaxValue;
        bool hay = false;
        for (int dx = -radio; dx <= radio; dx++)
            for (int dz = -radio; dz <= radio; dz++)
            {
                Vector2Int c = new Vector2Int(c0.x + dx, c0.y + dz);
                Vector3 cm = new Vector3((c.x + 0.5f) * tamanoCelda, 0f, (c.y + 0.5f) * tamanoCelda);
                float d = Vector3.Distance(cm, m);
                if (d < 600f || d > 3000f || d >= mejor) continue;
                if (!EsDeCorona(c) || !TraeBarco(c)) continue;
                // La armada no se vende. Si la celda ya está cargada, manda el barco que de verdad navega ahí
                // (pudo salir armada cuando te buscaban más, aunque hoy la Corona ya te haya olvidado un poco).
                IABarco ya = BarcoDeCelda(c);
                if (ya != null) { VidaBarco v = ya.GetComponent<VidaBarco>(); if (ya.deArmada || ya.Capturado || (v != null && v.Hundido)) continue; }
                else if ((Hash(c, 4243) & 0x7fffffff) % 100 < Fama.ProbArmada) continue;
                Vector3 l = OrigenFlotante.ALocal(cm); l.y = 0f;
                bool marcado = false;
                if (nav != null)
                    foreach (Navegacion.Marca mk in nav.Marcas)
                        if (mk.nombre == Fama.MarcaMercante && Celda(mk.pos) == c) { marcado = true; break; }
                if (marcado) continue;
                mejor = d; centro = l; hay = true;
            }
        return hay;
    }

    // El barco que ya navega en una celda cargada (null si no está cargada o aún no se arma)
    IABarco BarcoDeCelda(Vector2Int c)
    {
        if (!celdas.TryGetValue(c, out List<GameObject> lista)) return null;
        foreach (GameObject g in lista)
        {
            if (g == null) continue;
            IABarco ia = g.GetComponent<IABarco>();
            if (ia != null) return ia;
        }
        return null;
    }

    void Generar(Vector2Int c)
    {
        var lista = new List<GameObject>();
        celdas[c] = lista;
        var rnd = new System.Random(Hash(c));

        var plan = Planear(c, rnd);
        var hechas = new List<(Vector3 pos, float orilla)>();
        foreach (IslaPlan ip in plan)
        {
            hechas.Add((ip.pos, ip.r * 1.2f));
            Transform isla = GeneradorIsla.Crear(ip.nombre, OrigenFlotante.ALocal(ip.pos), ip.r, ip.semilla, false, materiales);   // pos es del mundo "de verdad"
            Isla comp = isla.GetComponent<Isla>();
            comp.id = ip.id;
            comp.generada = true;
            isla.SetParent(transform, true);
            lista.Add(isla.gameObject);
            IslasCreadas++;
        }

        // Barco enemigo: más probable y más grande mientras más lejos del inicio
        Vector2 centroCelda = new Vector2((c.x + 0.5f) * tamanoCelda, (c.y + 0.5f) * tamanoCelda);
        float dist = centroCelda.magnitude;
        if (dist > zonaSegura && !Limpias.Contains(c))
        {
            if (rnd.NextDouble() < ProbBarco(dist)) enemigosPendientes.Add((c, hechas));   // se arma en otro cuadro
        }
    }

    // Un barco enemigo con la misma lógica que el del jugador: molde, alargado, ancho, pisos y cañones instalados
    // Un barco pirata se arma en varios cuadros (uno grande trababa el juego casi un segundo): de a uno
    bool armando;
    System.Collections.IEnumerator ArmarEnemigo(Vector2Int c, System.Random rnd, float dist, List<(Vector3 pos, float orilla)> hechas)
    {
        armando = true;
        var res = new Astillero.Resultado();
        var it = CrearEnemigo(res, c, rnd, dist, hechas);
        while (true)
        {
            double t0 = Cronos.Ahora;
            bool sigue;
            try { sigue = it.MoveNext(); }
            catch (System.Exception ex) { Debug.LogException(ex); sigue = false; }
            Cronos.Anotar("barco pirata (un cuadro de armado)", t0);
            PeorBarcoMs = Mathf.Max(PeorBarcoMs, (float)(Cronos.Ahora - t0));
            if (!sigue) break;
            yield return null;
        }
        armando = false;
        GameObject e = res.barco;
        if (e == null)
        {
            // No cupo el barco en la celda (sin agua libre): si el mercader la vendió como ruta de la Corona, se quita
            if (celdas.ContainsKey(c)) Fama.RevisarRutaCorona(c, null);
            yield break;
        }
        // Si mientras se armaba te alejaste y la celda se quitó, el barco sobra
        if (!celdas.TryGetValue(c, out List<GameObject> lista) || Limpias.Contains(c)) { Destroy(e); yield break; }
        lista.Add(e); celdaDe[e] = c;
        IABarco ia = e.GetComponent<IABarco>();
        if (ia != null) { ia.celda = c; ia.deCelda = true; Fama.AlAparecer(ia); Fama.RevisarRutaCorona(c, ia); }   // ¿es el pirata de un encargo guardado? ¿o una ruta vendida?
    }

    void OnDisable() => armando = false;   // una corrutina cortada no deja el mundo sin piratas

    System.Collections.IEnumerator CrearEnemigo(Astillero.Resultado salida, Vector2Int c, System.Random rnd, float dist, List<(Vector3 pos, float orilla)> hechas)
    {
        int moldeMax = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(0f, dist - zonaSegura) / metrosPorMolde), 0, FormaBarco.UltimoMolde);
        int molde = Mathf.Clamp(moldeMax - rnd.Next(0, 3), 0, FormaBarco.UltimoMolde);   // justo afuera de la zona segura salen balsas; luego botes y chalupas
        int extra = Mathf.Min(FormaBarco.MaxPasos, Mathf.FloorToInt(dist / 1500f));
        int a = rnd.Next(0, extra + 1), b = rnd.Next(0, extra + 1), cp = rnd.Next(0, extra / 2 + 1);
        FormaBarco.Medidas(molde, a, b, cp, out float L, out _, out float h);

        // Buscar agua libre dentro de la celda (lejos de islas y de ti)
        Personaje p = Personaje.Instancia;
        for (int intento = 0; intento < 8; intento++)
        {
            float margen = L + 20f;
            if (margen * 2f >= tamanoCelda) yield break;
            Vector3 pos = new Vector3(c.x * tamanoCelda + margen + (float)rnd.NextDouble() * (tamanoCelda - 2f * margen), 0f,
                                      c.y * tamanoCelda + margen + (float)rnd.NextDouble() * (tamanoCelda - 2f * margen));
            if (p != null && Vector3.Distance(pos, OrigenFlotante.AMundo(p.transform.position)) < 180f) continue;
            bool libre = true;
            Vector3 desp = OrigenFlotante.Desplazamiento;
            foreach (Isla s in Isla.Todas)
            {
                float d = Vector2.Distance(new Vector2(s.cx + desp.x, s.cz + desp.z), new Vector2(pos.x, pos.z));
                if (d < s.orilla + L + 40f) { libre = false; break; }
            }
            foreach (var hc in hechas) if (Vector3.Distance(hc.pos, pos) < hc.orilla + L + 40f) libre = false;
            if (!libre) continue;

            pos = OrigenFlotante.ALocal(pos);   // de aquí en adelante, en las coordenadas de la escena
            pos.y = Olas.Altura(pos) + h / 2f - (FormaBarco.De(molde).balsa ? 0.3f : 1.2f);
            float rumbo = (float)rnd.NextDouble() * 360f;
            var res = new Astillero.Resultado();
            var it = FormaBarco.ConstruirPorPartes(res, molde, a, b, cp, pos, rumbo, materialesEnemigo, maderaBalsa, lonaBalsa);
            while (it.MoveNext()) yield return null;
            GameObject g = res.barco;
            if (g == null) yield break;
            bool corona = EsDeCorona(c);
            // Si la Corona te busca, en parte de sus celdas navega la armada en vez de un mercante.
            // Tirada aparte (no usa rnd), así el resto de la celda sale igual que siempre.
            bool armada = corona && (Hash(c, 4243) & 0x7fffffff) % 100 < Fama.ProbArmada;
            g.name = FormaBarco.Nombre(molde, a, b, cp) + (armada ? " de la Armada" : corona ? " de la Corona" : " pirata");

            // Cañones: entre la mitad y todas las ranuras, y a veces los de proa y popa
            Canones cn = g.GetComponent<Canones>();
            float f = 0.5f + (float)rnd.NextDouble() * 0.5f;
            if (armada) f = 1f;   // la armada sale con todas sus ranuras artilladas
            cn.controlJugador = false;
            cn.recarga = 3.6f;
            cn.Fijar(Mathf.Max(1, Mathf.RoundToInt(cn.RanurasLado(LadoCanon.Babor) * f)),
                     Mathf.Max(1, Mathf.RoundToInt(cn.RanurasLado(LadoCanon.Estribor) * f)),
                     rnd.NextDouble() < 0.5 ? 1 : 0, rnd.NextDouble() < 0.3 ? 1 : 0);

            IABarco ia = g.AddComponent<IABarco>();
            ia.tripulacion = Mathf.Clamp(2 + molde / 2 + cp, 2, 12);
            ia.materialTripulante = tripulante;
            ia.materialEspada = espada;
            ia.patrullaPropia = true;
            ia.deCorona = corona;   // mercante: navega su ruta y no ataca
            ia.deArmada = armada;   // armada: te persigue desde más lejos
            ia.casa = g.transform.position;   // (si el origen flotante se corrió mientras se armaba, pos ya no vale)
            ia.radioPatrulla = 220f;
            ia.distanciaAlerta = 260f + L * 2f;
            ia.distanciaAtaque = Mathf.Max(170f, L * 3f);
            if (armada) { ia.distanciaAlerta += 200f; ia.distanciaAtaque += 60f; ia.radioPatrulla = 320f; }

            VidaBarco vb = g.GetComponent<VidaBarco>();
            if (vb != null) vb.reaparece = false;   // hundido, se va al fondo (su celda queda limpia)
            g.transform.SetParent(transform, true);
            EnemigosCreados++;
            salida.barco = g;
            yield break;
        }
    }

    // Lo que saldrá en una celda, sin crear nada (mismas tiradas que Generar, en el mismo orden).
    // pos es del mundo "de verdad". Sirve para saber de antemano qué islas hay lejos (rumores del mercader).
    public struct IslaPlan { public Vector3 pos; public float r; public string nombre, id; public int semilla; }
    List<IslaPlan> Planear(Vector2Int c, System.Random rnd)
    {
        var plan = new List<IslaPlan>();
        var hechas = new List<(Vector3 pos, float orilla)>();
        // 0, 1 o 2 islas por celda
        double tirada = rnd.NextDouble();
        int n = tirada < 0.3 ? 0 : tirada < 0.82 ? 1 : 2;
        for (int i = 0; i < n; i++)
        {
            double t = rnd.NextDouble();
            float r = 22f + (float)(t * t) * 70f;            // muchas pequeñas, pocas grandes
            float margen = r * 1.2f + 60f;                    // así nunca se pisan islas de celdas vecinas
            if (margen * 2f >= tamanoCelda) continue;
            float x = c.x * tamanoCelda + margen + (float)rnd.NextDouble() * (tamanoCelda - 2f * margen);
            float z = c.y * tamanoCelda + margen + (float)rnd.NextDouble() * (tamanoCelda - 2f * margen);
            Vector3 pos = new Vector3(x, 0f, z);
            int semillaIsla = Hash(c, i + 1);
            string nombre = Nombre(new System.Random(semillaIsla));

            if (Choca(pos, r, hechas)) continue;
            hechas.Add((pos, r * 1.2f));
            plan.Add(new IslaPlan { pos = pos, r = r, nombre = nombre, semilla = semillaIsla, id = c.x + "," + c.y + "," + i });
        }
        return plan;
    }
    public List<IslaPlan> IslasDeCelda(Vector2Int c) => Planear(c, new System.Random(Hash(c)));

    // No encima de las islas de la escena ni de otra de la misma celda
    static bool Choca(Vector3 pos, float r, List<(Vector3 pos, float orilla)> hechas)
    {
        float orilla = r * 1.2f;
        foreach (Isla s in Isla.Todas)
        {
            if (s == null || s.generada) continue;
            // s.cx/s.cz son posiciones locales (corridas por el origen flotante) y pos es del mundo de verdad
            float dx = s.cx + OrigenFlotante.Desplazamiento.x - pos.x, dz = s.cz + OrigenFlotante.Desplazamiento.z - pos.z, min = s.orilla + orilla + 120f;
            if (dx * dx + dz * dz < min * min) return true;
        }
        foreach (var h in hechas)
            if (Vector3.Distance(h.pos, pos) < h.orilla + orilla + 60f) return true;
        return false;
    }

    // Nombres de pirata para las islas nuevas (el que la descubre podrá cambiarlo más adelante)
    static readonly string[] Tipos = { "Isla", "Isla", "Cayo", "Islote", "Peñón", "Atolón" };
    static readonly string[] Apellidos =
    {
        "de la Calavera", "del Tiburón", "de los Ahorcados", "Esmeralda", "del Ron", "de la Niebla", "del Coral",
        "Perdida", "del Kraken", "de las Gaviotas", "del Ahogado", "de la Sirena", "del Tesoro", "Maldita",
        "de los Huesos", "del Cangrejo", "de la Tortuga", "del Loro", "Sombría", "de la Bruma", "del Cuervo",
        "de Plata", "Negra", "del Diablo", "de la Luna", "del Náufrago", "de las Perlas", "del Ancla", "Roja", "del Fuego"
    };

    static string Nombre(System.Random r)
    {
        string tipo = Tipos[r.Next(Tipos.Length)];
        string ap = Apellidos[r.Next(Apellidos.Length)];
        // Concordancia: "Cayo Perdido", "Islote Negro", "Atolón Maldito"...
        bool masculino = tipo != "Isla";
        if (masculino)
        {
            if (ap == "Perdida") ap = "Perdido";
            else if (ap == "Maldita") ap = "Maldito";
            else if (ap == "Sombría") ap = "Sombrío";
            else if (ap == "Negra") ap = "Negro";
            else if (ap == "Roja") ap = "Rojo";
        }
        // Un apellido de lugar para que no se repitan tanto: "Isla del Ahogado del Norte", "Cayo Negro Mayor"...
        string[] lugar = { "", "", "", " Mayor", " Menor", " del Norte", " del Sur", " del Este", " del Oeste", masculino ? " Viejo" : " Vieja", " Gemela", " Escondida" };
        string l = lugar[r.Next(lugar.Length)];
        if (masculino && l == " Gemela") l = " Gemelo";
        if (masculino && l == " Escondida") l = " Escondido";
        return tipo + " " + ap + l;
    }
}
