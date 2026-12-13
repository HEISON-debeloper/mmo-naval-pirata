using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

// Guarda la partida en un archivo (se crea solo al darle Play):
// dónde estás, vida, hambre y sed, lo que llevas, tu barco (molde, tamaño, mejoras, cañones, daño y bodega),
// los hornos que armaste y las islas que descubriste. El mundo infinito sale igual siempre (misma semilla),
// así que no hace falta guardarlo.
// Se guarda sola cada 30 s y al salir. F5 guarda ya. F8 borra la partida (al volver a entrar empiezas de cero).
public class Guardado : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    internal static void Crear() => new GameObject("Guardado").AddComponent<Guardado>();

    const float CadaSegundos = 30f;
    public static string Ruta => Path.Combine(Application.persistentDataPath, "partida.json");
    static string Respaldo => Ruta + ".bak";                                                            // la partida anterior a la última guardada
    public static string RutaAnterior => Path.Combine(Application.persistentDataPath, "partida.anterior.json");   // la que se apartó con "Nueva partida"
    public static bool HayAnterior => File.Exists(RutaAnterior);
    static Guardado instancia;
    static string avisoAlCargar;   // si la partida estaba dañada

    [System.Serializable] class Cosa { public string tipo; public int n; }
    [System.Serializable] class IslaConocida { public string id, nombre; public Vector3 centro; public float orilla; public bool mercado, propio; }
    [System.Serializable] class HornoGuardado { public Vector3 pos; public float rumbo; }
    [System.Serializable] class MercadoGuardado { public int semilla; public List<string> k = new List<string>(); public List<float> v = new List<float>(); }

    [System.Serializable]
    class Datos
    {
        public int version = 1;
        public Vector3 posJugador;
        public bool aBordo;
        public float vida = 100f, hambre = 100f, sed = 100f;
        public float hora = -1f;   // hora del día (-1 = partidas viejas)
        public int marineros;              // tu tripulación
        public float moral = -1f;          // -1 = partidas viejas
        public float sinFruta;             // horas de la tripulación sin fruta (escorbuto)
        public float sinFrutaPirata;       // horas del pirata sin fruta (escorbuto propio)
        public float faltaRonda;           // horas del juego para poder invitar otra ronda de ron (0 = ya se puede)
        public int famaHundidos;           // piratas enemigos que hundiste (fama pirata)
        public int busquedaCorona;         // mercantes de la Corona que hundiste o capturaste (0 en partidas viejas)
        public float calmaCorona;          // horas del juego sin atacar a la Corona (cada 72 olvida un mercante)
        public bool hayEncargo;            // encargo de caza del mercader: celda y nombre del pirata buscado
        public Vector2Int encargoCelda;
        public string encargoNombre = "";
        public int encargoRecompensa;
        public float travesia;             // metros de la travesía actual (corredera); 0 si no ibas a bordo
        public List<Cosa> inventario = new List<Cosa>();

        public bool tieneBarco;
        public int molde, largo, ancho, alto, nivelCasco, nivelVelas;
        public int cBabor, cEstribor, cProa, cPopa, nivelBarriles;
        public float vidaBarco = 1f;   // fracción de la vida máxima
        public Vector3 posBarco;
        public float rumboBarco;
        public List<Cosa> bodega = new List<Cosa>();
        public int pinturaCasco = -1, pinturaVelas = -1, pinturaBandera = -1;   // partidas viejas (-1 = color original)
        public string pintura = "";   // pintura del Taller (colores por parte, dibujos y mascarón)

        public List<HornoGuardado> hornos = new List<HornoGuardado>();
        public List<IslaConocida> islas = new List<IslaConocida>();
        public List<Navegacion.Marca> marcas = new List<Navegacion.Marca>();   // marcas puestas en la carta
        public List<Vector3> estela = new List<Vector3>();   // ruta del barco en la carta (x, z del mundo; y = 1 es un corte)
        public List<Vector2Int> celdasLimpias = new List<Vector2Int>();
        public List<Pecios.Pecio> pecios = new List<Pecios.Pecio>();         // barcos hundidos que quedan en el mar
        public Apariencia.Datos apariencia;   // tu pirata (camisa, maquillaje, falda…)
        public int besosCapitanes, besosCanoneros;
        public bool luwyn;                    // Luwyn Antena Caída desbloqueado
        public List<string> pactos = new List<string>();        // pactos malditos atados a tu barco
        public List<string> altaresUsados = new List<string>(); // islas cuyo altar ya se apagó         // zonas sin pirata (ya lo hundiste o capturaste)
        public List<MercadoGuardado> mercados = new List<MercadoGuardado>();    // cómo quedó la oferta en cada mercado
        public List<CajaBotin.Guardada> cajas = new List<CajaBotin.Guardada>(); // cajas de botín que siguen flotando (la tuya al morir)
    }

    float t;
    bool listo;      // no se guarda hasta terminar de cargar
    bool borrada;    // con F8 se deja de guardar en esta sesión

    void Awake() => instancia = this;

    IEnumerator Start()
    {
        Datos d = Leer();
        if (d != null) Sanear(d);
        if (d != null)
            try { RecordarMundo(d); }
            catch (System.Exception e) { Debug.LogError("Partida: no se pudo recordar el mundo: " + e); }
        CicloDia.Hora = d != null && d.hora >= 0f ? d.hora : 9f;   // partida nueva: de mañana   // antes de que el mundo genere las primeras zonas
        yield return null;
        yield return null;   // que el personaje y el mundo arranquen primero
        if (d != null) yield return Aplicar(d);
        listo = true;
        if (avisoAlCargar != null) { Notificaciones.Mostrar(avisoAlCargar, Notificaciones.Tipo.Alerta, 10f); avisoAlCargar = null; }
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        Personaje p = Personaje.Instancia;
        if (k != null && p != null)
        {
            if (Teclas.Pulsada(Accion.Guardar) && listo) { GuardarAhora(); }
            if (Teclas.Pulsada(Accion.BorrarPartida))
                Ventanas.Confirmar("Borrar la partida", "Se borra todo lo guardado: tu barco, la mochila, las islas descubiertas y la pintura. Al volver a entrar empiezas de cero.\n\nEsto no se puede deshacer.",
                    "Borrar la partida", BorrarPartida, true);
        }
        // Si algo falló a mitad de la carga, el guardado no puede quedar apagado para siempre
        if (!listo && Time.timeSinceLevelLoad > 30f) { listo = true; Debug.LogWarning("Partida: la carga no terminó bien; se vuelve a guardar igual"); }
        if (!listo || borrada) return;
        t += Time.deltaTime;
        if (t >= CadaSegundos) { t = 0f; Guardar(); }
    }

    void OnApplicationQuit() { if (listo && !borrada) Guardar(); }
    // En el teléfono el sistema puede cerrar la app en segundo plano sin avisar: se guarda al salir de ella
    void OnApplicationPause(bool pausa) { if (pausa && listo && !borrada) Guardar(); }

    // Guardar ya (F5, menú de pausa)
    public void GuardarAhora()
    {
        if (!listo) return;
        borrada = false; Guardar();
        Notificaciones.Mostrar("Partida guardada", Notificaciones.Tipo.Exito, 3f, "check");
    }

    // Borra el archivo; la partida actual sigue en memoria hasta cerrar (si vuelves a guardar, se recupera)
    public void BorrarPartida()
    {
        Apartar();
        borrada = true;
        Notificaciones.Mostrar("Partida borrada. Al volver a entrar empiezas de cero (" + Teclas.Nombre(Accion.Guardar) + " la vuelve a guardar). Se puede recuperar desde el menú principal.", Notificaciones.Tipo.Alerta, 6f);
    }

    // La partida actual no se borra: se aparta como "anterior" (se puede recuperar desde el menú principal)
    public static void Apartar()
    {
        try
        {
            if (!File.Exists(Ruta)) return;
            // La anterior de antes no se borra: queda con fecha (antes, empezar de cero dos veces la perdía para siempre)
            if (File.Exists(RutaAnterior))
                File.Move(RutaAnterior, Path.Combine(Application.persistentDataPath, "partida.anterior-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"));
            File.Move(Ruta, RutaAnterior);
            if (File.Exists(Respaldo)) File.Delete(Respaldo);
        }
        catch (System.Exception e) { Debug.LogWarning("No se pudo apartar la partida: " + e.Message); }
    }

    // Cambia la partida actual por la anterior (y la actual queda como anterior)
    public static void RecuperarAnterior()
    {
        if (!HayAnterior) return;
        if (instancia != null) instancia.borrada = true;   // que esta sesión no la pise antes de recargar
        try
        {
            string cambio = Ruta + ".cambio";
            if (File.Exists(cambio)) File.Delete(cambio);
            if (File.Exists(Ruta)) File.Move(Ruta, cambio);
            File.Move(RutaAnterior, Ruta);
            if (File.Exists(cambio)) File.Move(cambio, RutaAnterior);
            if (File.Exists(Respaldo)) File.Delete(Respaldo);
        }
        catch (System.Exception e) { Debug.LogWarning("No se pudo recuperar la partida: " + e.Message); }
    }

    public static bool HayPartida => File.Exists(Ruta);
    public bool Listo => listo;

    // ---------- Guardar ----------
    void Guardar()
    {
        Personaje p = Personaje.Instancia;
        if (p == null) return;
        Datos d = new Datos();
        d.posJugador = OrigenFlotante.AMundo(p.transform.position);   // posiciones "de verdad" (sin el origen flotante)
        d.vida = p.Vida;
        d.hora = CicloDia.Hora;
        Tripulacion tr = Tripulacion.Mia;
        if (tr != null) { d.marineros = tr.marineros; d.moral = tr.moral; d.sinFruta = tr.horasSinFruta; d.faltaRonda = tr.HorasParaRonda; }
        Supervivencia sup = p.GetComponent<Supervivencia>();
        if (sup != null) { d.hambre = sup.Hambre; d.sed = sup.Sed; d.sinFrutaPirata = sup.HorasSinFruta; }
        Inventario inv = p.GetComponent<Inventario>();
        if (inv != null) foreach (var c in inv.Todo) if (c.Value > 0) d.inventario.Add(new Cosa { tipo = c.Key, n = c.Value });

        ControlBarco b = p.barco;
        VidaBarco vb = b != null ? b.GetComponent<VidaBarco>() : null;
        // Un barco que se está hundiendo también se guarda (reaparece a los pocos segundos): si no, guardar justo en ese
        // momento (o salir del juego) perdía el barco para siempre
        bool hundiendose = vb != null && vb.Hundido;
        if (b != null && b.gameObject.activeInHierarchy)
        {
            d.tieneBarco = true;
            d.aBordo = p.estado != Personaje.Estado.Libre && p.BarcoActual == b;
            FormaBarco.Leer(b, out d.molde, out d.largo, out d.ancho, out d.alto);
            PiezasBarco pz = b.GetComponent<PiezasBarco>();
            if (pz != null) { d.nivelCasco = pz.nivelCasco; d.nivelVelas = pz.nivelVelas; }
            Canones cn = b.GetComponent<Canones>();
            if (cn != null) { d.cBabor = cn.enBabor; d.cEstribor = cn.enEstribor; d.cProa = cn.enProa; d.cPopa = cn.enPopa; d.nivelBarriles = cn.nivelBarriles; }
            if (vb != null && vb.vidaMaxima > 0f) d.vidaBarco = hundiendose ? 1f : vb.vida / vb.vidaMaxima;
            d.posBarco = OrigenFlotante.AMundo(b.transform.position);
            d.rumboBarco = b.transform.eulerAngles.y;
            Pintura pt = b.GetComponent<Pintura>();
            // Con el Taller abierto la pintura del barco es solo una vista previa (sin pagar): se guarda la de antes
            if (pt != null && Taller.Abierto && Taller.PinturaActual == pt && Taller.Antes != null) d.pintura = JsonUtility.ToJson(Taller.Antes);
            else if (pt != null && pt.AlgoPintado()) d.pintura = pt.AJson();
            Bodega bd = b.GetComponent<Bodega>();
            if (bd != null && !hundiendose) foreach (var c in bd.Todo) if (c.Value > 0) d.bodega.Add(new Cosa { tipo = c.Key, n = c.Value });
        }

        foreach (Horno h in Horno.Todos)
            if (h != null) d.hornos.Add(new HornoGuardado { pos = OrigenFlotante.AMundo(h.transform.position), rumbo = h.transform.eulerAngles.y });

        Navegacion nav = Navegacion.Instancia;
        if (nav != null)
            foreach (var kv in nav.Descubiertas)
                d.islas.Add(new IslaConocida { id = kv.Key, nombre = kv.Value.nombre, centro = OrigenFlotante.AMundo(kv.Value.centro), orilla = kv.Value.orilla, mercado = kv.Value.mercado, propio = kv.Value.propio });
        if (nav != null) d.travesia = d.aBordo ? nav.TravesiaMetros : 0f;
        d.famaHundidos = Fama.Hundidos;
        d.busquedaCorona = Fama.Busqueda;
        d.calmaCorona = Fama.HorasCalma;
        d.hayEncargo = Fama.EncargoParaGuardar(out d.encargoCelda, out d.encargoNombre, out d.encargoRecompensa);
        if (nav != null) foreach (var m in nav.Marcas) d.marcas.Add(new Navegacion.Marca { nombre = m.nombre, pos = OrigenFlotante.AMundo(m.pos), icono = m.icono });
        // La estela guarda los cortes con y = 1 (NaN no se puede escribir en el archivo)
        if (nav != null)
            foreach (Vector3 e in nav.Estela)
                d.estela.Add(float.IsNaN(e.y) ? new Vector3(0f, 1f, 0f) : OrigenFlotante.AMundo(new Vector3(e.x, 0f, e.z)));
        d.celdasLimpias.AddRange(MundoInfinito.Limpias);
        foreach (var pe in Pecios.Todos) d.pecios.Add(new Pecios.Pecio { nombre = pe.nombre, pos = OrigenFlotante.AMundo(pe.pos), largo = pe.largo, rumbo = pe.rumbo, dia = pe.dia, saqueado = pe.saqueado, rumor = pe.rumor });
        d.cajas = CajaBotin.ParaGuardar();
        d.apariencia = Apariencia.Jugador.Copia();
        d.pactos.AddRange(Pactos.Activos); d.altaresUsados.AddRange(Pactos.Usados);
        d.besosCapitanes = Apariencia.BesosCapitanes; d.besosCanoneros = Apariencia.BesosCanoneros; d.luwyn = Apariencia.LuwynDesbloqueado;
        foreach (var kv in Mercader.Recordados)
        {
            var mg = new MercadoGuardado { semilla = kv.Key };
            foreach (var e in kv.Value.mercado) { mg.k.Add(e.Key); mg.v.Add(e.Value); }
            d.mercados.Add(mg);
        }

        try
        {
            string tmp = Ruta + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(d, false));   // sin sangrías: archivo más chico y más rápido de escribir
            // Cambio atómico: la partida anterior queda como respaldo (.bak) por si la nueva sale dañada
            if (File.Exists(Ruta))
            {
                try { File.Replace(tmp, Ruta, Respaldo); }
                catch   // algunos sistemas no permiten Replace: copia de respaldo a mano
                {
                    File.Copy(Ruta, Respaldo, true);
                    File.Delete(Ruta);
                    File.Move(tmp, Ruta);
                }
            }
            else File.Move(tmp, Ruta);
        }
        catch (System.Exception e) { Debug.LogWarning("No se pudo guardar la partida: " + e.Message); }
    }

    // ---------- Cargar ----------
    static Datos Leer()
    {
        // Un guardado cortado a mitad (solo quedó el .tmp) se recupera
        if (!File.Exists(Ruta) && File.Exists(Ruta + ".tmp") && LeerDe(Ruta + ".tmp") != null)
            try { File.Move(Ruta + ".tmp", Ruta); } catch { }
        if (!File.Exists(Ruta)) return null;
        Datos d = LeerDe(Ruta);
        if (d != null) return d;
        // La partida está dañada: no se pisa, se aparta con otro nombre y se intenta el respaldo
        string danada = Path.Combine(Application.persistentDataPath, "partida.dañada-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
        try { File.Move(Ruta, danada); } catch { }
        d = File.Exists(Respaldo) ? LeerDe(Respaldo) : null;
        if (d != null)
        {
            try { File.Copy(Respaldo, Ruta, true); } catch { }
            avisoAlCargar = "La partida guardada estaba dañada: se cargó la copia anterior (unos 30 s antes).";
            return d;
        }
        avisoAlCargar = "La partida guardada estaba dañada y no se pudo leer. Se guardó aparte (" + Path.GetFileName(danada) + ") y empiezas de cero.";
        return null;
    }

    static void RecordarMundo(Datos d)
    {
        if (d.celdasLimpias != null) foreach (Vector2Int c in d.celdasLimpias) MundoInfinito.Limpias.Add(c);
        Pecios.Fijar(d.pecios);
        Apariencia.Fijar(d.apariencia, d.besosCapitanes, d.besosCanoneros, d.luwyn);
        Pactos.Fijar(d.pactos, d.altaresUsados);
        if (d.mercados != null)
            foreach (MercadoGuardado mg in d.mercados)
            {
                var dic = new Dictionary<string, float>();
                for (int i = 0; i < mg.k.Count && i < mg.v.Count; i++) dic[mg.k[i]] = mg.v[i];
                Mercader.Restaurar(mg.semilla, dic);
            }
    }

    static Datos LeerDe(string ruta)
    {
        try
        {
            string texto = File.ReadAllText(ruta);
            if (string.IsNullOrWhiteSpace(texto) || !texto.TrimStart().StartsWith("{")) return null;
            return JsonUtility.FromJson<Datos>(texto);
        }
        catch (System.Exception e) { Debug.LogWarning("No se pudo leer " + Path.GetFileName(ruta) + ": " + e.Message); return null; }
    }

    // Una partida editada a mano o dañada no puede colgar el juego: nada de nulos, NaN ni números absurdos
    static void Sanear(Datos d)
    {
        d.posJugador = Finito(d.posJugador);
        d.posBarco = Finito(d.posBarco);
        d.vida = Num(d.vida, 100f); d.hambre = Num(d.hambre, 100f); d.sed = Num(d.sed, 100f);
        d.hora = Num(d.hora, -1f); d.moral = Num(d.moral, -1f); d.sinFruta = Mathf.Clamp(Num(d.sinFruta, 0f), 0f, 10000f); d.faltaRonda = Mathf.Clamp(Num(d.faltaRonda, 0f), 0f, 24f); d.vidaBarco = Num(d.vidaBarco, 1f); d.rumboBarco = Num(d.rumboBarco, 0f);
        d.marineros = Mathf.Clamp(d.marineros, 0, 40);
        d.largo = Mathf.Clamp(d.largo, 0, FormaBarco.MaxPasos);
        d.ancho = Mathf.Clamp(d.ancho, 0, FormaBarco.MaxPasos);
        d.alto = Mathf.Clamp(d.alto, 0, FormaBarco.MaxPasos);
        d.nivelCasco = Mathf.Clamp(d.nivelCasco, 0, 10); d.nivelVelas = Mathf.Clamp(d.nivelVelas, 0, 10); d.nivelBarriles = Mathf.Clamp(d.nivelBarriles, 0, 10);
        d.cBabor = Mathf.Clamp(d.cBabor, 0, 200); d.cEstribor = Mathf.Clamp(d.cEstribor, 0, 200); d.cProa = Mathf.Clamp(d.cProa, 0, 10); d.cPopa = Mathf.Clamp(d.cPopa, 0, 10);
        Cosas(ref d.inventario); Cosas(ref d.bodega);
        if (d.islas == null) d.islas = new List<IslaConocida>();
        d.islas.RemoveAll(i => i == null || string.IsNullOrEmpty(i.id));
        foreach (var i in d.islas) { i.centro = Finito(i.centro); i.orilla = Num(i.orilla, 30f); }
        if (d.marcas != null) { d.marcas.RemoveAll(m => m == null); foreach (var m in d.marcas) m.pos = Finito(m.pos); }
        d.travesia = Mathf.Clamp(Num(d.travesia, 0f), 0f, 1e8f);
        if (d.estela == null) d.estela = new List<Vector3>();
        d.estela.RemoveAll(e => !float.IsFinite(e.x) || !float.IsFinite(e.y) || !float.IsFinite(e.z));
        if (d.estela.Count > Navegacion.MaxEstela) d.estela.RemoveRange(0, d.estela.Count - Navegacion.MaxEstela);
        if (d.hornos == null) d.hornos = new List<HornoGuardado>();
        d.hornos.RemoveAll(h => h == null);
        foreach (var h in d.hornos) h.pos = Finito(h.pos);
        if (d.pecios != null) { d.pecios.RemoveAll(x => x == null); foreach (var x in d.pecios) x.pos = Finito(x.pos); }
        if (d.mercados != null)
        {
            d.mercados.RemoveAll(m => m == null || m.k == null || m.v == null);
            foreach (var m in d.mercados)
                for (int i = m.k.Count - 1; i >= 0; i--)
                    if (string.IsNullOrEmpty(m.k[i]) || i >= m.v.Count || !float.IsFinite(m.v[i])) { m.k.RemoveAt(i); if (i < m.v.Count) m.v.RemoveAt(i); }
        }
        if (d.pactos != null) d.pactos.RemoveAll(string.IsNullOrEmpty);
        if (d.altaresUsados != null) d.altaresUsados.RemoveAll(string.IsNullOrEmpty);
        d.besosCapitanes = Mathf.Max(0, d.besosCapitanes); d.besosCanoneros = Mathf.Max(0, d.besosCanoneros);
    }

    static void Cosas(ref List<Cosa> l)
    {
        if (l == null) { l = new List<Cosa>(); return; }
        l.RemoveAll(c => c == null || string.IsNullOrEmpty(c.tipo));
        foreach (Cosa c in l) c.n = Mathf.Clamp(c.n, 0, 1000000);
    }

    static float Num(float v, float siNo) => float.IsFinite(v) ? v : siNo;
    static Vector3 Finito(Vector3 v)
    {
        if (!float.IsFinite(v.x) || !float.IsFinite(v.y) || !float.IsFinite(v.z)) return Vector3.zero;
        // Nada más lejos que 1000 km (más allá ni las olas ni la física aguantan)
        return Vector3.ClampMagnitude(v, 1000000f);
    }

    IEnumerator Aplicar(Datos d)
    {
        Personaje p = Personaje.Instancia;
        if (p == null) yield break;

        // Islas descubiertas y lo que llevas
        Navegacion nav = Navegacion.Instancia;
        if (nav != null)
            foreach (IslaConocida i in d.islas)
                nav.Recordar(i.id, new Navegacion.Conocida { nombre = i.nombre, centro = OrigenFlotante.ALocal(i.centro), orilla = i.orilla, mercado = i.mercado, propio = i.propio });
        if (nav != null && d.marcas != null) { nav.Marcas.Clear(); foreach (var m in d.marcas) { m.pos = OrigenFlotante.ALocal(m.pos); nav.Marcas.Add(m); } }
        if (nav != null && d.estela.Count > 0)
        {
            nav.Estela.Clear();
            foreach (Vector3 e in d.estela)
                nav.Estela.Add(e.y > 0.5f ? new Vector3(0f, float.NaN, 0f) : OrigenFlotante.ALocal(Finito(new Vector3(e.x, 0f, e.z))));
        }
        Inventario inv = p.GetComponent<Inventario>();
        if (inv != null) foreach (Cosa c in d.inventario) inv.Fijar(c.tipo, c.n);
        p.FijarVida(d.vida);
        Supervivencia sup = p.GetComponent<Supervivencia>();
        if (sup != null) { sup.Fijar(d.hambre, d.sed); sup.FijarSinFruta(Num(d.sinFrutaPirata, 0f)); }
        Fama.Fijar(d.famaHundidos);
        Fama.FijarBusqueda(d.busquedaCorona);
        Fama.FijarCalma(d.calmaCorona);
        if (d.hayEncargo) Fama.FijarEncargo(d.encargoCelda, d.encargoNombre, d.encargoRecompensa);

        // Primero se lleva al personaje a donde estaba, para que el mundo infinito arme las islas de esa zona
        Vector3 donde = d.tieneBarco && d.aBordo ? d.posBarco : d.posJugador;
        p.Teletransportar(OrigenFlotante.ALocal(donde) + Vector3.up * 2f);   // si está lejos, el origen flotante corre el mundo
        float espera = 0f;
        while (espera < 1.5f) { espera += Time.deltaTime; yield return null; }

        Fabricacion fab = p.GetComponent<Fabricacion>();
        foreach (HornoGuardado h in d.hornos)
            if (fab != null) fab.CrearHorno(OrigenFlotante.ALocal(h.pos), h.rumbo);

        if (d.tieneBarco && fab != null)
        {
            // Si había un barco propio de la escena (el balandro de prueba), se cambia por el guardado
            if (p.barco != null) Destroy(p.barco.gameObject);
            ControlBarco b = fab.CrearBarcoPropio(d.molde, d.largo, d.ancho, d.alto, OrigenFlotante.ALocal(d.posBarco), d.rumboBarco);
            if (d.nivelCasco + d.nivelVelas > 0) b.gameObject.AddComponent<PiezasBarco>().Copiar(d.nivelCasco, d.nivelVelas);
            Canones cn = b.GetComponent<Canones>();
            if (cn != null) { cn.Fijar(d.cBabor, d.cEstribor, d.cProa, d.cPopa); cn.nivelBarriles = d.nivelBarriles; }
            VidaBarco vb = b.GetComponent<VidaBarco>();
            if (vb != null) vb.vida = Mathf.Max(1f, vb.vidaMaxima * Mathf.Clamp01(d.vidaBarco));
            if (d.bodega.Count > 0)
            {
                Bodega bd = b.GetComponent<Bodega>();
                if (bd == null) bd = b.gameObject.AddComponent<Bodega>();
                foreach (Cosa c in d.bodega) bd.Fijar(c.tipo, c.n);
            }
            if (!string.IsNullOrEmpty(d.pintura))
                try { b.gameObject.AddComponent<Pintura>().DeJson(d.pintura); }
                catch (System.Exception e) { Debug.LogWarning("Partida: la pintura guardada estaba dañada: " + e.Message); }
            else if (d.pinturaCasco >= 0 || d.pinturaVelas >= 0 || d.pinturaBandera >= 0)
            {
                Pintura pt = b.gameObject.AddComponent<Pintura>();
                pt.DesdePaleta(d.pinturaCasco, d.pinturaVelas, d.pinturaBandera);
                pt.Aplicar();
            }
            yield return null;   // que el barco nuevo arranque (física, cubierta)
        }

        CajaBotin.Restaurar(d.cajas, p.materialMadera);
        // La tripulación va después del barco: con el balandro de la escena todavía puesto, no cabían todos
        Tripulacion.Mia?.Fijar(d.marineros, d.moral, d.sinFruta);
        Tripulacion.Mia?.FijarRonda(d.faltaRonda);
        if (d.tieneBarco && d.aBordo)
        {
            // Las millas de la corredera se ponen ya al timón: mientras el pirata esperaba fuera del barco se reiniciaron
            if (p.IrAlTimonPropio() && nav != null) nav.FijarTravesia(d.travesia);
        }
        else p.Teletransportar(OrigenFlotante.ALocal(d.posJugador) + Vector3.up * 0.3f);
        p.Avisar("Partida cargada");
    }
}
