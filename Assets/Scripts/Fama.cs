using UnityEngine;

// Fama pirata: cada barco pirata enemigo que hundes tú (cañón, barril en llamas o espolón) o capturas suma fama.
// Con la fama llega un título ("Grumete", "Corsario"…) que sale en la carta. Se guarda con la partida.
// Es el primer paso de la reputación: más adelante la Corona mandará armadas contra los más famosos.
public static class Fama
{
    public static int Hundidos { get; private set; }

    static readonly int[] umbrales = { 0, 1, 3, 6, 10, 15, 25 };
    static readonly string[] titulos = { "Grumete", "Pirata novato", "Bucanero", "Corsario", "Capitán temido", "Azote del mar", "Terror de los siete mares" };

    public static string Titulo => titulos[Nivel(Hundidos)];

    static int Nivel(int n)
    {
        int i = 0;
        while (i + 1 < umbrales.Length && n >= umbrales[i + 1]) i++;
        return i;
    }

    // Cuántos faltan para el siguiente título (0 si ya tienes el más alto)
    public static int Faltan
    {
        get { int i = Nivel(Hundidos); return i + 1 < umbrales.Length ? umbrales[i + 1] - Hundidos : 0; }
    }

    // Lo llama VidaBarco al hundirse un barco: cuenta si lo hundió el barco del jugador y era un pirata enemigo
    public static void Hundido(VidaBarco victima, VidaBarco atacante)
    {
        Personaje p = Personaje.Instancia;
        if (victima == null || atacante == null || p == null || p.barco == null) return;
        if (atacante.gameObject != p.barco.gameObject || victima == atacante) return;
        IABarco ia = victima.GetComponent<IABarco>();
        if (ia == null || ia.Capturado) return;
        if (ia.deCorona) { QuitarMarcaMercante(ia); SumarBusqueda(ia.deArmada ? "Hundiste un barco de la Armada" : "Hundiste un mercante de la Corona"); return; }
        Sumar(p, "Pirata hundido");
        CobrarEncargo(p, ia);
    }

    // Lo llama IABarco cuando un barco pirata se queda sin tripulación (capturado).
    // Cuenta igual que hundirlo si fue cerca de ti (tu espada, tus marineros o tus cañones lo vaciaron).
    public static void Capturado(IABarco ia)
    {
        Personaje p = Personaje.Instancia;
        if (ia == null || p == null) return;
        if ((ia.transform.position - p.transform.position).sqrMagnitude > 400f * 400f) return;   // lejos: no fue cosa tuya
        if (ia.deCorona) { QuitarMarcaMercante(ia); SumarBusqueda(ia.deArmada ? "Capturaste un barco de la Armada" : "Capturaste un mercante de la Corona"); return; }   // no es un pirata vencido, pero la Corona lo anota
        Sumar(p, "Pirata capturado");
        CobrarEncargo(p, ia);
    }

    // Rumor de la Corona: la marca de la carta donde el mercader dijo que navega un mercante.
    // Al hundirlo o capturarlo se quita (la de su celda).
    public const string MarcaMercante = "Mercante de la Corona";

    static void QuitarMarcaMercante(IABarco ia)
    {
        Navegacion nav = Navegacion.Instancia;
        MundoInfinito mundo = MundoInfinito.Instancia;
        if (nav == null || mundo == null || ia == null || !ia.deCelda) return;
        for (int k = nav.Marcas.Count - 1; k >= 0; k--)
            if (nav.Marcas[k].nombre == MarcaMercante && mundo.Celda(nav.Marcas[k].pos) == ia.celda) nav.Marcas.RemoveAt(k);
    }

    // ¿Este barco es el mercante de una ruta de la Corona que compraste? (la brújula lo sigue desde más lejos)
    public static bool EsDeRuta(IABarco ia)
    {
        if (ia == null || !ia.deCelda || !ia.deCorona || ia.deArmada || ia.Capturado) return false;
        Navegacion nav = Navegacion.Instancia;
        MundoInfinito mundo = MundoInfinito.Instancia;
        if (nav == null || mundo == null) return false;
        foreach (Navegacion.Marca mk in nav.Marcas)
            if (mk != null && mk.nombre == MarcaMercante && mundo.Celda(mk.pos) == ia.celda) return true;
        return false;
    }

    // Al armarse el barco de una celda: si el mercader la vendió como ruta de la Corona pero ahí no navega
    // un mercante (salió la armada porque te buscan más, o no cupo ningún barco), la marca se quita con aviso.
    public static void RevisarRutaCorona(Vector2Int celda, IABarco ia)
    {
        if (ia != null && ia.deCorona && !ia.deArmada) return;   // ahí está el mercante: la marca vale
        Navegacion nav = Navegacion.Instancia;
        MundoInfinito mundo = MundoInfinito.Instancia;
        if (nav == null || mundo == null) return;
        bool quitada = false;
        for (int k = nav.Marcas.Count - 1; k >= 0; k--)
            if (nav.Marcas[k].nombre == MarcaMercante && mundo.Celda(nav.Marcas[k].pos) == celda) { nav.Marcas.RemoveAt(k); quitada = true; }
        if (!quitada) return;
        Notificaciones.Mostrar(ia != null && ia.deArmada
            ? "La ruta de la Corona cambió: donde iba el mercante ahora navega la Armada. Se quitó de tu carta."
            : "El mercante de la Corona ya no pasa por ahí. Se quitó de tu carta.", Notificaciones.Tipo.Info, 6f, "pergamino");
    }

    // Lo llama MundoInfinito cada medio segundo: si la celda de una ruta comprada quedó vacía (otro hundió el mercante,
    // lo capturaron lejos de ti o la partida se guardó así), la marca ya no lleva a nada y se quita con aviso.
    public static void LimpiarRutasPerdidas()
    {
        Navegacion nav = Navegacion.Instancia;
        MundoInfinito mundo = MundoInfinito.Instancia;
        if (nav == null || mundo == null || MundoInfinito.Limpias.Count == 0) return;
        bool quitada = false;
        for (int k = nav.Marcas.Count - 1; k >= 0; k--)
            if (nav.Marcas[k] != null && nav.Marcas[k].nombre == MarcaMercante && MundoInfinito.Limpias.Contains(mundo.Celda(nav.Marcas[k].pos)))
            { nav.Marcas.RemoveAt(k); quitada = true; }
        if (quitada)
            Notificaciones.Mostrar("El mercante de tu ruta de la Corona ya no navega por ahí. Se quitó de tu carta.", Notificaciones.Tipo.Info, 6f, "pergamino");
    }

    // ---------- Encargo de caza ----------
    // El mercader señala un pirata que asola su ruta y paga una recompensa si lo hundes o lo capturas tú.
    // Se guarda con la partida por la celda donde nace el pirata: el mundo sale igual, así que al volver a abrirla
    // el mismo pirata reaparece en su celda y vuelve a ser el buscado (aunque te persiguiera fuera de ella; si lo hundiste, se pierde).
    static IABarco encargo;
    public static int RecompensaEncargo { get; private set; }
    static bool pendiente;              // encargo cargado de la partida cuyo pirata aún no aparece
    static Vector2Int celdaPendiente;
    static string nombrePendiente;
    static Vector2Int encargoCelda;     // celda y nombre del buscado, apuntados al tomarlo (el barco destruido ya no los da)
    static string encargoNombre;
    static bool encargoDeCelda;

    // Nombre del pirata buscado mientras su barco no está cargado (te alejaste de su zona); "" si no hay
    public static string NombrePendiente
    {
        get
        {
            IABarco e = Encargo;   // actualiza el estado
            return e == null && pendiente && RecompensaEncargo > 0 ? nombrePendiente.Replace(" enemigo", "").Replace(" pirata", "") : "";
        }
    }

    static void Tomar(IABarco ia)
    {
        encargo = ia;
        pendiente = false;
        encargoDeCelda = ia.deCelda; encargoCelda = ia.celda; encargoNombre = ia.name;
    }

    // El pirata buscado (null si no hay encargo o ya no sirve: destruido o capturado lejos de ti)
    public static IABarco Encargo
    {
        get
        {
            if (encargo != null && encargo.Capturado) encargo = null;
            // Te alejaste y su celda se descargó (el barco se destruyó sin hundirse): el encargo espera a que reaparezca
            if (!ReferenceEquals(encargo, null) && encargo == null)
            {
                if (encargoDeCelda && !MundoInfinito.Limpias.Contains(encargoCelda))
                { celdaPendiente = encargoCelda; nombrePendiente = encargoNombre; pendiente = true; }
                encargo = null;
            }
            if (pendiente && MundoInfinito.Limpias.Contains(celdaPendiente)) { pendiente = false; RecompensaEncargo = 0; }   // su celda quedó vacía
            return encargo;
        }
    }

    // Para guardar: la celda y el nombre del pirata buscado (también si aún no reaparece tras cargar)
    public static bool EncargoParaGuardar(out Vector2Int celda, out string nombre, out int recompensa)
    {
        IABarco e = Encargo;
        if (e != null)
        {
            // Hundido (por otro, no por ti): el encargo ya no sirve
            VidaBarco v = e.GetComponent<VidaBarco>();
            if (v != null && v.Hundido) { celda = default; nombre = ""; recompensa = 0; return false; }
        }
        if (e != null && e.deCelda) { celda = e.celda; nombre = e.name; recompensa = RecompensaEncargo; return true; }
        celda = celdaPendiente; nombre = nombrePendiente; recompensa = RecompensaEncargo;
        return e == null && pendiente;
    }

    // Al cargar la partida: el encargo queda esperando a que su pirata aparezca (o se toma ya si está creado)
    public static void FijarEncargo(Vector2Int celda, string nombre, int recompensa)
    {
        encargo = null; pendiente = false; RecompensaEncargo = 0;
        if (string.IsNullOrEmpty(nombre) || recompensa <= 0) return;
        // Partida de antes de la 0.70.0: si en su celda ahora navega un mercante de la Corona, el buscado ya no sale
        if (MundoInfinito.Instancia != null && MundoInfinito.Instancia.EsDeCorona(celda)) return;
        // Si te perseguía fuera de su zona al guardar, su celda quedó marcada como vacía; el buscado sigue vivo
        // (hundido o capturado no se guarda), así que vuelve a nacer en su celda
        MundoInfinito.Limpias.Remove(celda);
        celdaPendiente = celda; nombrePendiente = nombre; pendiente = true;
        RecompensaEncargo = Mathf.Clamp(recompensa, 1, 100000);
        foreach (IABarco e in IABarco.Registrados) { AlAparecer(e); if (!pendiente) break; }
    }

    // Lo llama MundoInfinito al crear un pirata en su celda
    public static void AlAparecer(IABarco ia)
    {
        if (!pendiente || ia == null || !ia.deCelda || ia.Capturado) return;
        if (ia.celda != celdaPendiente || ia.name != nombrePendiente) return;
        Tomar(ia);
    }

    // Lo llama MundoInfinito antes de borrar un perseguidor que se quedó muy atrás: si es el buscado,
    // su celda deja de estar vacía para que reaparezca allí y el encargo espere (antes se perdía)
    public static void AlPerderse(IABarco ia)
    {
        if (ia == null || !ia.deCelda || ia.Capturado || !ReferenceEquals(ia, encargo)) return;
        VidaBarco v = ia.GetComponent<VidaBarco>();
        if (v != null && v.Hundido) return;
        MundoInfinito.Limpias.Remove(ia.celda);
    }

    public static string NombreDe(IABarco ia) => ia == null ? "" : ia.name.Replace(" enemigo", "").Replace(" pirata", "");

    // Busca el pirata más cercano al mercader (entre 150 m y 3 km) que siga peleando. Devuelve false si no hay ninguno.
    public static bool Encargar(Vector3 desde)
    {
        IABarco mejor = null;
        float dMejor = float.MaxValue;
        foreach (IABarco e in IABarco.Registrados)
        {
            if (e == null || e.Capturado || e.Rendido || e.deCorona) continue;
            VidaBarco v = e.GetComponent<VidaBarco>();
            if (v != null && v.Hundido) continue;
            Vector3 d = e.transform.position - desde; d.y = 0f;
            float m = d.magnitude;
            if (m < 150f || m > 3000f || m >= dMejor) continue;
            dMejor = m; mejor = e;
        }
        if (mejor == null) return false;
        Tomar(mejor);
        // Más paga cuanto más tripulación lleva (de 4 marineros: 90 de oro)
        RecompensaEncargo = 50 + 10 * Mathf.Max(1, mejor.tripulacion);
        return true;
    }

    static void CobrarEncargo(Personaje p, IABarco ia)
    {
        if (ia == null || ia != encargo) return;
        Inventario inv = p.GetComponent<Inventario>();
        if (inv != null) inv.Agregar(Inventario.Oro, RecompensaEncargo);
        Notificaciones.Mostrar("¡Encargo cumplido! El mercader te paga " + RecompensaEncargo + " de oro por " + NombreDe(ia),
            Notificaciones.Tipo.Exito, 6f, "moneda");
        encargo = null;
        RecompensaEncargo = 0;
    }

    // Vencer al kraken es una hazaña que se cuenta en todos los puertos: vale como 3 piratas vencidos
    public const int FamaKraken = 3;
    public static void KrakenVencido()
    {
        Personaje p = Personaje.Instancia;
        if (p == null) return;
        int antes = Nivel(Hundidos);
        Hundidos += FamaKraken;
        int ahora = Nivel(Hundidos);
        if (ahora > antes)
            Notificaciones.Mostrar("¡Venciste al kraken! Ahora te llaman «" + titulos[ahora] + "» (" + Hundidos + " vencidos)", Notificaciones.Tipo.Exito, 6f, "bandera");
        else
            p.Avisar("Venciste al kraken: en los puertos ya se cuenta la historia (+" + FamaKraken + " de fama, " + Hundidos + " vencidos)");
    }

    static void Sumar(Personaje p, string que)
    {
        int antes = Nivel(Hundidos);
        Hundidos++;
        int ahora = Nivel(Hundidos);
        if (ahora > antes)
            Notificaciones.Mostrar("¡Tu fama crece! Ahora te llaman «" + titulos[ahora] + "» (" + Hundidos + " piratas vencidos)", Notificaciones.Tipo.Exito, 6f, "bandera");
        else
            p.Avisar(que + ": tu fama crece (" + Hundidos + " vencidos)");
    }

    // Nombre del siguiente título (null si ya tienes el más alto)
    public static string Siguiente
    {
        get { int i = Nivel(Hundidos); return i + 1 < titulos.Length ? titulos[i + 1] : null; }
    }

    // Nivel del título (0 = Grumete … 6 = Terror de los siete mares)
    public static int NivelActual => Nivel(Hundidos);

    // Los marineros quieren navegar con un capitán famoso: cada título baja 2 de oro el contrato (de 30 hasta 18)
    public static int PrecioContrato(int baseOro) => Mathf.Max(1, baseOro - 2 * NivelActual);

    // Los mercaderes no regatean con un pirata temido: cada título sube 2 % lo que te pagan al vender (hasta +12 %).
    // Siempre por debajo del margen del mercader (30 %), así comprar y revender en la misma isla no da oro gratis.
    public static float BonoVenta => 1f + 0.02f * NivelActual;

    // ---------- Búsqueda de la Corona ----------
    // Cada mercante de la Corona que hundes o capturas cerca la anota: no suma fama pirata, pero la Corona te busca.
    // Se guarda con la partida y sale en la carta. Más adelante, con mucha búsqueda, saldrá la armada a por ti.
    public static int Busqueda { get; private set; }

    static readonly int[] umbralesBusqueda = { 1, 3, 6 };
    static readonly string[] nivelesBusqueda = { "Te vigilan", "Te buscan", "Orden de captura" };

    // Cómo te ve la Corona ("" si aún no la has atacado)
    // Desde «Te buscan» la Corona manda la armada: en parte de sus celdas navega un barco de guerra en vez de un mercante
    // (la mitad con «Te buscan», casi todas con «Orden de captura»).
    public static int ProbArmada => Busqueda >= umbralesBusqueda[2] ? 80 : Busqueda >= umbralesBusqueda[1] ? 50 : 0;

    public static string NivelBusqueda
    {
        get
        {
            string t = "";
            for (int i = 0; i < umbralesBusqueda.Length; i++) if (Busqueda >= umbralesBusqueda[i]) t = nivelesBusqueda[i];
            return t;
        }
    }

    static void SumarBusqueda(string que)
    {
        string antes = NivelBusqueda;
        Busqueda++;
        HorasCalma = 0f;   // la Corona vuelve a contar desde cero
        string ahora = NivelBusqueda;
        if (ahora != antes)
            Notificaciones.Mostrar(que + ". La Corona te anota: «" + ahora + "» (" + Busqueda + (Busqueda == 1 ? " mercante" : " mercantes") + ")",
                Notificaciones.Tipo.Alerta, 6f, "bandera");
        else if (Personaje.Instancia != null)
            Personaje.Instancia.Avisar(que + ": la Corona te busca (" + Busqueda + " mercantes)");
    }

    // Soborno en un puerto: el mercader hace llegar oro a la Corona y te borra un mercante de la lista.
    // Devuelve el nivel nuevo ("" si ya no te busca). Las armadas que ya navegan no se van, pero salen menos.
    public static string BajarBusqueda()
    {
        if (Busqueda > 0) Busqueda--;
        return NivelBusqueda;
    }

    public static void FijarBusqueda(int n) => Busqueda = Mathf.Clamp(n, 0, 100000);

    // La Corona olvida con el tiempo: cada 3 días del juego (3 horas reales) sin atacarla te borra un mercante de la lista.
    // Lo llama Supervivencia cada cuadro con las horas del juego que pasaron (no corre con el menú abierto). Se guarda con la partida.
    public const float HorasOlvido = 72f;
    public static float HorasCalma { get; private set; }

    public static void PasarHoras(float horas)
    {
        if (Busqueda <= 0) { HorasCalma = 0f; return; }
        HorasCalma += horas;
        if (HorasCalma < HorasOlvido) return;
        HorasCalma = 0f;
        Busqueda--;
        string nivel = NivelBusqueda;
        Notificaciones.Mostrar(nivel.Length > 0
            ? "Tres días sin atacar a la Corona: te borra un mercante de la lista. La Corona: «" + nivel + "» (" + Busqueda + ")"
            : "Tres días sin atacar a la Corona: ya no te busca.", Notificaciones.Tipo.Info, 6f, "bandera");
    }

    // Días del juego (redondeados hacia arriba) que faltan para que la Corona olvide un mercante
    public static int DiasParaOlvido => Mathf.Max(1, Mathf.CeilToInt((HorasOlvido - HorasCalma) / 24f));

    public static void FijarCalma(float horas) => HorasCalma = float.IsNaN(horas) || float.IsInfinity(horas) ? 0f : Mathf.Clamp(horas, 0f, HorasOlvido);

    public static void Fijar(int n) => Hundidos = Mathf.Clamp(n, 0, 100000);
    public static void Reiniciar() { Hundidos = 0; Busqueda = 0; HorasCalma = 0f; encargo = null; RecompensaEncargo = 0; pendiente = false; }
}
