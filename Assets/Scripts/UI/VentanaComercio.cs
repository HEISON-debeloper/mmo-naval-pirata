using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Mercado (Tab junto a un mercader): pestañas Vender y Comprar. Cada artículo muestra lo que llevas, el precio por unidad
// de esta isla ("barato aquí" / "caro aquí"), una cantidad (con "Máx") y el total antes de confirmar.
// Vender mucho de lo mismo baja el precio (cada lote un 3 %), comprar lo sube; se recupera con el tiempo.
public class VentanaComercio : Ventana
{
    static VentanaComercio i;
    public static VentanaComercio I => i ??= new VentanaComercio();

    readonly Componentes.Pestanas pestanas;
    readonly VisualElement listaVender, listaComprar;
    readonly Label nota;   // la nota de arriba cambia si tu fama sube lo que te pagan
    readonly Label oro, isla, tripEstado, tripNota, rumorTexto, encargoTexto, sobornoTexto;
    readonly Button contratar, despedir, ronda, rumor, rumorAltar, rumorCorona, rumorKraken, encargo, soborno;
    readonly List<Articulo> articulos = new List<Articulo>();
    string elegirTipo; bool elegirVender;

    class Articulo
    {
        public string tipo; public bool vender;
        public VisualElement raiz;
        public Label tiene, unidad, etiqueta, total;
        public Componentes.Contador cantidad;
        public Button boton;
    }

    static Personaje P => Personaje.Instancia;
    static Inventario Inv => P != null ? P.GetComponent<Inventario>() : null;
    static Mercader M => P != null ? Mercader.Cercano(P.transform.position) : null;

    VentanaComercio() : base("comercio", "Mercado", "mercader", 820f, 600f)
    {
        var cab = Estilo.Fila(8f); cab.style.marginBottom = 8f;
        isla = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Texto, Estilo.FuenteMedia);
        isla.style.flexGrow = 1f;
        cab.Add(isla);
        cab.Add(Iconos.Crear("moneda", 20f, Estilo.Oro));
        oro = Estilo.Etiqueta("0", Estilo.TamTitulo * 0.85f, Estilo.Oro, Estilo.FuenteNegrita); oro.style.marginLeft = 6f;
        cab.Add(oro);
        Contenido.Add(cab);
        nota = Estilo.Pequena(NotaBase);
        nota.style.marginBottom = 8f;
        Contenido.Add(nota);

        pestanas = new Componentes.Pestanas();
        var pv = pestanas.Agregar("Vender", "balanza");
        var pc = pestanas.Agregar("Comprar", "moneda");
        var pt = pestanas.Agregar("Tripulación", "tripulacion");
        var pr = pestanas.Agregar("Rumores", "pergamino");
        Contenido.Add(pestanas);
        var sv = Componentes.Lista(); pv.Add(sv);
        listaVender = Estilo.Columna(); sv.Add(listaVender);
        var sc = Componentes.Lista(); pc.Add(sc);
        listaComprar = Estilo.Columna(); sc.Add(listaComprar);

        // Tripulación: contratar y despedir marineros
        var ct = Estilo.Columna(); ct.style.paddingTop = 8f; pt.Add(ct);
        tripEstado = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Texto, Estilo.FuenteNegrita);
        ct.Add(tripEstado);
        tripNota = Estilo.Pequena(""); tripNota.style.marginTop = 6f; tripNota.style.whiteSpace = WhiteSpace.Normal;
        ct.Add(tripNota);
        var bt = Estilo.Fila(10f); bt.style.marginTop = 12f;
        contratar = Componentes.Boton("Contratar (" + Tripulacion.PrecioContrato + " oro)", () =>
        {
            Tripulacion tr = Tripulacion.Mia;
            if (tr == null) return;
            string no = tr.PuedeContratar();
            if (no != null) { Notificaciones.Alerta(no); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
            tr.Contratar();
            Notificaciones.Mostrar("Contrataste un marinero (" + tr.marineros + "/" + tr.Maximo + ")", Notificaciones.Tipo.Comercio, 4f, "moneda");
            Actualizar();
        }, "moneda", Componentes.Variante.Primario, 36f);
        despedir = Componentes.Boton("Despedir uno", () =>
        {
            Tripulacion tr = Tripulacion.Mia;
            if (tr != null && tr.Despedir()) Notificaciones.Info("Despediste un marinero (" + tr.marineros + ")");
            Actualizar();
        }, "cerrar", Componentes.Variante.Fantasma, 36f);
        Tooltip.Asignar(contratar, () => Tripulacion.Mia?.PuedeContratar() ?? "Contratar un marinero");
        bt.Add(contratar); bt.Add(despedir);
        ct.Add(bt);
        // Ronda de ron: una vez al día, invitar a la tripulación sube la moral
        ronda = Componentes.Boton("Invitar una ronda", () =>
        {
            Tripulacion tr = Tripulacion.Mia;
            if (tr == null) return;
            string no = tr.PuedeInvitar();
            if (no != null) { Notificaciones.Alerta(no); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
            int cuesta = tr.PrecioRonda;
            bool llena = tr.moral >= 100f;   // ya estaban contentos: la moral no sube, pero igual brindan
            tr.Invitar();
            Notificaciones.Mostrar("¡Ron para todos! La tripulación brinda por su capitán (" + (llena ? "la moral ya está al máximo" : "moral +" + Mathf.RoundToInt(Tripulacion.MoralRonda)) + ", " + cuesta + " oro)",
                Notificaciones.Tipo.Comercio, 4f, "moneda");
            // Con el ron se suelta la lengua: a veces un marinero cuenta gratis dónde se hundió un barco
            // (si ya tienes un pecio pendiente, cuenta de un altar maldito; si tampoco, de dónde vieron al kraken;
            // y si ya sabes del kraken, por dónde navega un mercante de la Corona)
            Mercader mr = M; Personaje yo = P;
            if (mr != null && yo != null)
            {
                var rnd = new System.Random(mr.semilla ^ System.Environment.TickCount);
                if (rnd.NextDouble() < ProbRumorRonda)
                {
                    const string intro = "Con el ron, un marinero viejo suelta la lengua: ";
                    // Primero un pecio; si ya tienes uno pendiente (o no hay sitio), un altar; y si tampoco, dónde vieron al kraken
                    bool dado = Pecios.PecioDeRumor == null && DarRumorPecio(mr, yo, rnd, intro);
                    if (!dado && !Pactos.HayMarcaAltar()) dado = DarRumorAltar(mr, yo, intro);   // un altar pendiente basta
                    if (!dado) dado = DarRumorKraken(mr, yo, rnd, intro);
                    if (!dado) DarRumorCorona(mr, yo, intro);   // ya sabes del kraken: cuenta por dónde pasa un mercante de la Corona
                }
            }
            Actualizar();
        }, "moneda", Componentes.Variante.Normal, 36f);
        ronda.style.marginTop = 10f; ronda.style.alignSelf = Align.FlexStart;
        Tooltip.Asignar(ronda, () => Tripulacion.Mia?.PuedeInvitar() ?? "Invitar una ronda de ron: moral +" + Mathf.RoundToInt(Tripulacion.MoralRonda));
        ct.Add(ronda);

        // Rumores: por unas monedas, el mercader cuenta dónde se hundió un barco con su cofre intacto
        var cr = Estilo.Columna(); cr.style.paddingTop = 8f; pr.Add(cr);
        var rn = Estilo.Pequena("Los mercaderes oyen de todo. Por " + PrecioRumor + " de oro te cuentan dónde se hundió un barco con su cofre: queda marcado en tu carta. Bucea hasta el casco y abre el cofre con " + Teclas.Nombre(Accion.Usar) + ".");
        rn.style.whiteSpace = WhiteSpace.Normal;
        cr.Add(rn);
        rumorTexto = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Texto, Estilo.FuenteMedia);
        rumorTexto.style.whiteSpace = WhiteSpace.Normal; rumorTexto.style.marginTop = 10f;
        cr.Add(rumorTexto);
        rumor = Componentes.Boton("Pagar un rumor (" + PrecioRumor + " oro)", ComprarRumor, "moneda", Componentes.Variante.Primario, 36f);
        rumor.style.marginTop = 12f; rumor.style.alignSelf = Align.FlexStart;
        cr.Add(rumor);
        // Rumor de altar: dónde hay un altar maldito encendido (los pactos se sellan ahí)
        var ra = Estilo.Pequena("También saben de altares malditos en islas lejanas, donde el mar ofrece pactos. Por " + PrecioRumorAltar + " de oro te dicen en qué isla hay uno.");
        ra.style.whiteSpace = WhiteSpace.Normal; ra.style.marginTop = 16f;
        cr.Add(ra);
        rumorAltar = Componentes.Boton("Rumor de altar (" + PrecioRumorAltar + " oro)", ComprarRumorAltar, "pergamino", Componentes.Variante.Normal, 36f);
        rumorAltar.style.marginTop = 8f; rumorAltar.style.alignSelf = Align.FlexStart;
        cr.Add(rumorAltar);
        // Rumor de la Corona: por dónde navega un mercante con la bodega llena (la armada no se vende)
        var rc = Estilo.Pequena("Y saben las rutas de la Corona. Por " + PrecioRumorCorona + " de oro te dicen por dónde navega uno de sus mercantes, cargado de oro, hierro y fruta. Ojo: atacarlo te anota con la Corona.");
        rc.style.whiteSpace = WhiteSpace.Normal; rc.style.marginTop = 16f;
        cr.Add(rc);
        rumorCorona = Componentes.Boton("Ruta de la Corona (" + PrecioRumorCorona + " oro)", ComprarRumorCorona, "pergamino", Componentes.Variante.Normal, 36f);
        rumorCorona.style.marginTop = 8f; rumorCorona.style.alignSelf = Align.FlexStart;
        cr.Add(rumorCorona);
        // Rumor del kraken: dónde lo han visto (cerca de esa marca sale mucho más seguido)
        var rk = Estilo.Pequena("Los marineros viejos hablan del kraken. Por " + PrecioRumorKraken + " de oro te dicen dónde lo vieron por última vez: cerca de esa marca sale mucho más seguido. Llévate cañones (y su tinta se paga bien).");
        rk.style.whiteSpace = WhiteSpace.Normal; rk.style.marginTop = 16f;
        cr.Add(rk);
        rumorKraken = Componentes.Boton("Rumor del kraken (" + PrecioRumorKraken + " oro)", ComprarRumorKraken, "pergamino", Componentes.Variante.Normal, 36f);
        rumorKraken.style.marginTop = 8f; rumorKraken.style.alignSelf = Align.FlexStart;
        cr.Add(rumorKraken);
        // Encargo de caza: el mercader señala un pirata que asola su ruta y paga si lo hundes o lo capturas
        var re = Estilo.Pequena("Hay piratas que asaltan a los mercaderes. Pide un encargo (gratis): te dicen cuál y te pagan una recompensa si lo hundes o lo capturas. En la brújula y en la carta sale con «se busca».");
        re.style.whiteSpace = WhiteSpace.Normal; re.style.marginTop = 16f;
        cr.Add(re);
        encargoTexto = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Texto, Estilo.FuenteMedia);
        encargoTexto.style.whiteSpace = WhiteSpace.Normal; encargoTexto.style.marginTop = 8f;
        cr.Add(encargoTexto);
        encargo = Componentes.Boton("Pedir un encargo", PedirEncargo, "calavera", Componentes.Variante.Normal, 36f);
        encargo.style.marginTop = 8f; encargo.style.alignSelf = Align.FlexStart;
        cr.Add(encargo);
        // Soborno: si la Corona te busca, el mercader le hace llegar oro y te borra un mercante de su lista
        var rs = Estilo.Pequena("Si la Corona te busca, el mercader conoce a quién pagar. Por " + PrecioSoborno + " de oro te borran un mercante de la lista: baja la búsqueda y sale menos armada.");
        rs.style.whiteSpace = WhiteSpace.Normal; rs.style.marginTop = 16f;
        cr.Add(rs);
        sobornoTexto = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Texto, Estilo.FuenteMedia);
        sobornoTexto.style.whiteSpace = WhiteSpace.Normal; sobornoTexto.style.marginTop = 8f;
        cr.Add(sobornoTexto);
        soborno = Componentes.Boton("Sobornar a la Corona (" + PrecioSoborno + " oro)", PagarSoborno, "moneda", Componentes.Variante.Normal, 36f);
        soborno.style.marginTop = 8f; soborno.style.alignSelf = Align.FlexStart;
        cr.Add(soborno);

        foreach (string t in Mercader.SeVende) Crear(t, true, listaVender);
        foreach (string t in Mercader.SeCompra) Crear(t, false, listaComprar);
    }

    protected override float Refrescos => 4f;

    const string NotaBase = "Cada isla paga distinto: lleva lo barato de una a donde es caro. Vender mucho de lo mismo baja el precio un rato.";
    static string NotaFama => Fama.NivelActual > 0
        ? NotaBase + " Por tu fama de «" + Fama.Titulo + "» te pagan un " + Mathf.RoundToInt((Fama.BonoVenta - 1f) * 100f) + " % más al vender."
        : NotaBase;

    // Abrir directamente con un artículo (desde la mochila)
    public void Elegir(string tipo, bool vender) { elegirTipo = tipo; elegirVender = vender; }

    protected override void AlAbrir()
    {
        Mercader m = M;
        pestanas.Elegir(elegirTipo != null && !elegirVender ? 1 : 0, false);
        foreach (var a in articulos) { a.cantidad.Valor = 1; a.raiz.EnableInClassList("fila-lista--elegida", a.tipo == elegirTipo && a.vender == elegirVender); }
        elegirTipo = null;
        Actualizar();
        if (m == null) Notificaciones.Alerta("No hay un mercader cerca");
    }

    public override void Actualizar()
    {
        Mercader m = M; Inventario inv = Inv;
        if (m == null || inv == null) { if (Abierta) Ventanas.Cerrar(this); return; }
        Titulo = "Mercado de " + m.isla;
        isla.text = "Mercader de " + Estilo.Col(m.isla, Estilo.Oro);
        nota.text = NotaFama;
        int o = inv.Cantidad(Inventario.Oro);
        oro.text = o.ToString("N0");
        foreach (var a in articulos) Pintar(a, m, inv, o);
        PintarTripulacion();
        PintarRumor(inv.Cantidad(Inventario.Oro));
    }

    // ---------- Rumores ----------
    const int PrecioRumor = 30;
    static readonly string[] NombresRumor = { "la Santa Clara", "el Halcón Negro", "la Dama de Plata", "el San Telmo", "la Gaviota", "el Viejo Tiburón",
        "la Esperanza", "el Cuervo del Sur", "la Rosa de Cádiz", "el Lucero", "la Perla Gris", "el Galeón Real", "la Virgen del Mar", "el Corsario Manco" };

    void PintarRumor(int oroTengo)
    {
        PintarEncargo();
        PintarSoborno(oroTengo);
        rumorAltar.SetEnabled(ModoCreativo.Activo || oroTengo >= PrecioRumorAltar);
        rumorCorona.SetEnabled(ModoCreativo.Activo || oroTengo >= PrecioRumorCorona);
        rumorKraken.SetEnabled(!Kraken.HayMarca() && (ModoCreativo.Activo || oroTengo >= PrecioRumorKraken));
        Pecios.Pecio pend = Pecios.PecioDeRumor;
        Personaje yo = P;
        string texto = "";
        if (pend != null && yo != null)
        {
            texto = "Ya te contaron del pecio de " + Estilo.Col(pend.nombre, Estilo.Oro) + ": " + Lugar(pend.pos - yo.transform.position) +
                ". Vacía su cofre antes de pagar por otro rumor.";
            rumor.SetEnabled(false);
        }
        else rumor.SetEnabled(ModoCreativo.Activo || oroTengo >= PrecioRumor);
        // Lo demás que ya sabes (altares sin sellar, rutas de la Corona y la marca del kraken), para no pagar a ciegas
        if (yo != null) texto = SumarLinea(texto, RumoresPendientes(yo));
        rumorTexto.text = texto;
    }

    static string SumarLinea(string a, string b)
    {
        if (string.IsNullOrEmpty(b)) return a;
        return string.IsNullOrEmpty(a) ? b : a + "\n" + b;
    }

    // Una línea por altar marcado sin sellar, por cada ruta de la Corona comprada y otra si ya sabes dónde vieron al kraken
    static string RumoresPendientes(Personaje yo)
    {
        Navegacion nav = Navegacion.Instancia;
        if (nav == null) return "";
        string t = "";
        foreach (Navegacion.Marca mk in nav.Marcas)
        {
            if (mk == null || mk.nombre == null) continue;
            if (mk.nombre.StartsWith(Pactos.MarcaAltar))
            {
                // La marca se llama «Altar maldito (Isla)»: saca el nombre de la isla de los paréntesis
                int a = mk.nombre.IndexOf('('), b = mk.nombre.LastIndexOf(')');
                string isla = a >= 0 && b > a + 1 ? " en " + Estilo.Col(mk.nombre.Substring(a + 1, b - a - 1), Estilo.Oro) : "";
                t = SumarLinea(t, "Sabes de un altar maldito sin sellar" + isla + ", " + Lugar(mk.pos - yo.transform.position) + ".");
            }
            else if (mk.nombre == Kraken.MarcaAvistado)
                t = SumarLinea(t, "Vieron al " + Estilo.Col("kraken", Estilo.Oro) + " " + Lugar(mk.pos - yo.transform.position) + ".");
            else if (mk.nombre == Fama.MarcaMercante)
                t = SumarLinea(t, "Un " + Estilo.Col("mercante de la Corona", Estilo.Oro) + " navega " + Lugar(mk.pos - yo.transform.position) + ".");
        }
        return t;
    }

    const int PrecioRumorAltar = 40;
    void ComprarRumorAltar()
    {
        Mercader m = M; Inventario inv = Inv; Personaje yo = P;
        if (m == null || inv == null || yo == null) return;
        if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < PrecioRumorAltar)
        { Notificaciones.Alerta("Te falta oro: un rumor de altar cuesta " + PrecioRumorAltar); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
        if (!DarRumorAltar(m, yo, ""))
        { Notificaciones.Info("El mercader no sabe de ningún altar encendido por aquí. Prueba en otro puerto."); return; }   // no cobra
        if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, PrecioRumorAltar);
        Actualizar();
    }

    // Marca en la carta el altar encendido más cercano (500 m a 3 km) que aún no esté marcado y lo anuncia. Devuelve false si no hay.
    bool DarRumorAltar(Mercader m, Personaje yo, string intro)
    {
        if (!Pactos.AltarParaRumor(m.transform.position, out string isla, out Vector3 centro)) return false;
        Navegacion nav = Navegacion.Instancia;
        if (nav != null) nav.Marcas.Add(new Navegacion.Marca { nombre = Pactos.MarcaAltar + " (" + isla + ")", pos = centro });
        Notificaciones.Mostrar(intro + "«En " + isla + ", " + Lugar(centro - yo.transform.position) + ", brilla un altar verde. Cuidado con lo que pidas.» Quedó marcado en tu carta.",
            Notificaciones.Tipo.Descubrimiento, 7f, "pergamino");
        return true;
    }

    const int PrecioRumorCorona = 25;
    void ComprarRumorCorona()
    {
        Mercader m = M; Inventario inv = Inv; Personaje yo = P;
        if (m == null || inv == null || yo == null) return;
        if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < PrecioRumorCorona)
        { Notificaciones.Alerta("Te falta oro: una ruta de la Corona cuesta " + PrecioRumorCorona); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
        if (!DarRumorCorona(m, yo, ""))
        { Notificaciones.Info("El mercader no sabe de ningún mercante de la Corona por aquí. Prueba en otro puerto."); return; }   // no cobra
        if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, PrecioRumorCorona);
        Actualizar();
    }

    // Marca en la carta un mercante de la Corona (600 m a 3 km) que aún no esté marcado y lo anuncia. Devuelve false si no hay.
    bool DarRumorCorona(Mercader m, Personaje yo, string intro)
    {
        MundoInfinito mundo = MundoInfinito.Instancia;
        if (mundo == null || !mundo.MercanteParaRumor(m.transform.position, out Vector3 centro)) return false;
        Navegacion nav = Navegacion.Instancia;
        if (nav != null) nav.Marcas.Add(new Navegacion.Marca { nombre = Fama.MarcaMercante, pos = centro });
        Notificaciones.Mostrar(intro + "«Un mercante de la Corona navega " + Lugar(centro - yo.transform.position) + ", con la bodega llena.» Quedó marcado en tu carta.",
            Notificaciones.Tipo.Descubrimiento, 7f, "pergamino");
        return true;
    }

    const int PrecioRumorKraken = 35;
    void ComprarRumorKraken()
    {
        Mercader m = M; Inventario inv = Inv; Personaje yo = P;
        if (m == null || inv == null || yo == null) return;
        if (Kraken.HayMarca())
        { Notificaciones.Info("Ya sabes dónde vieron al kraken: está marcado en tu carta."); return; }   // no cobra
        if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < PrecioRumorKraken)
        { Notificaciones.Alerta("Te falta oro: el rumor del kraken cuesta " + PrecioRumorKraken); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
        if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, PrecioRumorKraken);
        DarRumorKraken(m, yo, new System.Random(m.semilla ^ System.Environment.TickCount), "");
        Actualizar();
    }

    // Marca en la carta dónde vieron al kraken y lo anuncia. Devuelve false si ya hay una marca del kraken.
    bool DarRumorKraken(Mercader m, Personaje yo, System.Random rnd, string intro)
    {
        if (Kraken.HayMarca()) return false;
        Vector3 sitio = Kraken.SitioParaRumor(m.transform.position, rnd);
        Navegacion nav = Navegacion.Instancia;
        if (nav != null) nav.Marcas.Add(new Navegacion.Marca { nombre = Kraken.MarcaAvistado, pos = sitio });
        Notificaciones.Mostrar(intro + "«Un ballenero juró que vio sus tentáculos " + Lugar(sitio - yo.transform.position) + ". No volvió a salir a pescar.» Quedó marcado en tu carta.",
            Notificaciones.Tipo.Descubrimiento, 7f, "pergamino");
        return true;
    }

    // ---------- Encargo de caza ----------
    void PintarEncargo()
    {
        IABarco buscado = Fama.Encargo;
        Personaje yo = P;
        if (buscado != null && yo != null)
        {
            encargoTexto.text = "Se busca: " + Estilo.Col(Fama.NombreDe(buscado), Estilo.Oro) + ", " + Lugar(buscado.transform.position - yo.transform.position) +
                ". Recompensa: " + Fama.RecompensaEncargo + " de oro.";
            encargo.SetEnabled(false);
            return;
        }
        // Te alejaste de su zona: el encargo sigue en pie y el pirata vuelve a salir al regresar (pedir otro lo reemplaza)
        string lejos = Fama.NombrePendiente;
        encargoTexto.text = lejos.Length > 0
            ? "Se busca: " + Estilo.Col(lejos, Estilo.Oro) + ", lejos de aquí (vuelve a su zona para verlo). Recompensa: " + Fama.RecompensaEncargo + " de oro."
            : "";
        encargo.SetEnabled(true);
    }

    void PedirEncargo()
    {
        Mercader m = M; Personaje yo = P;
        if (m == null || yo == null || Fama.Encargo != null) return;
        if (!Fama.Encargar(m.transform.position))
        { Notificaciones.Info("«Hoy no hay piratas cerca de esta isla.» Prueba más tarde o en otro puerto."); return; }
        IABarco buscado = Fama.Encargo;
        Notificaciones.Mostrar("«" + Fama.NombreDe(buscado) + " nos asalta " + Lugar(buscado.transform.position - yo.transform.position) +
            ". Húndelo o captúralo y te pago " + Fama.RecompensaEncargo + " de oro.»", Notificaciones.Tipo.Descubrimiento, 7f, "pergamino");
        Actualizar();
    }

    // ---------- Soborno a la Corona ----------
    const int PrecioSoborno = 60;

    void PintarSoborno(int oroTengo)
    {
        int b = Fama.Busqueda;
        sobornoTexto.text = b > 0
            ? "La Corona: " + Estilo.Col(Fama.NivelBusqueda, Estilo.Ambar) + " (" + b + (b == 1 ? " mercante" : " mercantes") + " en su lista). Olvida uno en " + Fama.DiasParaOlvido + (Fama.DiasParaOlvido == 1 ? " día" : " días") + " sin atacarla."
            : "La Corona no te busca.";
        soborno.SetEnabled(b > 0 && (ModoCreativo.Activo || oroTengo >= PrecioSoborno));
    }

    void PagarSoborno()
    {
        Inventario inv = Inv;
        if (M == null || inv == null || Fama.Busqueda <= 0) return;
        if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < PrecioSoborno)
        { Notificaciones.Alerta("Te falta oro: el soborno cuesta " + PrecioSoborno); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
        if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, PrecioSoborno);
        string nivel = Fama.BajarBusqueda();
        Notificaciones.Mostrar(nivel.Length > 0
            ? "«Hecho: un mercante menos en la lista.» La Corona: «" + nivel + "» (" + Fama.Busqueda + ")"
            : "«Hecho: la Corona ya no te busca.»", Notificaciones.Tipo.Comercio, 6f, "moneda");
        Actualizar();
    }

    // "a unos 900 m al noreste"
    static string Lugar(Vector3 d)
    {
        d.y = 0f;
        string[] rumbos = { "norte", "noreste", "este", "sureste", "sur", "suroeste", "oeste", "noroeste" };
        float ang = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
        int i = Mathf.RoundToInt(ang / 45f) % 8;
        return "a unos " + (Mathf.RoundToInt(d.magnitude / 50f) * 50) + " m al " + rumbos[i];
    }

    void ComprarRumor()
    {
        Mercader m = M; Inventario inv = Inv; Personaje yo = P;
        if (m == null || inv == null || yo == null) return;
        if (Pecios.PecioDeRumor != null) return;
        if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < PrecioRumor)
        { Notificaciones.Alerta("Te falta oro: un rumor cuesta " + PrecioRumor); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
        var rnd = new System.Random(m.semilla ^ System.Environment.TickCount);
        if (!DarRumorPecio(m, yo, rnd, ""))
        { Notificaciones.Info("El mercader no ha oído nada nuevo. Vuelve más tarde."); return; }
        if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, PrecioRumor);
        Actualizar();
    }

    // Probabilidad de que, al invitar una ronda, un marinero cuente gratis un rumor (pecio, altar, kraken o Corona)
    const double ProbRumorRonda = 0.4;

    // Crea un pecio de rumor cerca del puerto, lo marca en la carta y lo anuncia. Devuelve false si no hay sitio.
    bool DarRumorPecio(Mercader m, Personaje yo, System.Random rnd, string intro)
    {
        if (!Pecios.SitioParaRumor(m.transform.position, rnd, out Vector3 sitio)) return false;
        string nombre = NombresRumor[rnd.Next(NombresRumor.Length)];
        float largo = 26f + (float)rnd.NextDouble() * 18f;   // barcos medianos a grandes: buen botín
        Pecios.AgregarRumor(nombre, sitio, largo, (float)rnd.NextDouble() * 360f);
        Navegacion nav = Navegacion.Instancia;
        if (nav != null) nav.Marcas.Add(new Navegacion.Marca { nombre = "Pecio de " + nombre, pos = sitio });
        Notificaciones.Mostrar(intro + "«Dicen que " + nombre + " se hundió " + Lugar(sitio - yo.transform.position) + ", con la bodega llena.» Quedó marcado en tu carta.",
            Notificaciones.Tipo.Descubrimiento, 7f, "pergamino");
        return true;
    }

    void PintarTripulacion()
    {
        Tripulacion tr = Tripulacion.Mia;
        if (tr == null) return;
        tripEstado.text = tr.Estado;
        tripNota.text = "Cada marinero cuesta " + Tripulacion.PrecioContrato + " oro al contratarlo y cobra " + Tripulacion.Sueldo +
            " de oro al día" + (Fama.NivelActual > 0 ? " (tu fama de «" + Fama.Titulo + "» abarata el contrato)" : "") + ". Comen 1 coco o fruta por cada 2 cada 6 horas (de la bodega o de tu mochila).\n" +
            "Con un marinero por cada 2 cañones recargas hasta un 30 % más rápido; con el barco lleno, las velas empujan un 10 % más; y pelean contra los piratas que te abordan.\n" +
            "Sin paga o sin comida baja la moral, y con la moral muy baja se van en el puerto. Una ronda de ron al día la sube " + Mathf.RoundToInt(Tripulacion.MoralRonda) + " (y con el ron, a veces alguien cuenta dónde se hundió un barco, dónde hay un altar, dónde vieron al kraken o por dónde pasa un mercante de la Corona)." +
            (tr.marineros > 0 ? "\nAhora: recarga ×" + tr.FactorRecarga.ToString("0.00") + " · velas ×" + tr.FactorVelas.ToString("0.00") : "");
        Label lc = contratar.Q<Label>();   // el precio cambia con la fama
        if (lc != null) lc.text = "Contratar (" + Tripulacion.PrecioContrato + " oro)";
        string no = tr.PuedeContratar();
        contratar.SetEnabled(no == null);
        despedir.SetEnabled(tr.marineros > 0);
        Label lr = ronda.Q<Label>();   // el precio cambia con los marineros
        if (lr != null) lr.text = "Invitar una ronda (" + tr.PrecioRonda + " oro)";
        ronda.SetEnabled(tr.PuedeInvitar() == null);
    }

    void Crear(string tipo, bool vender, VisualElement donde)
    {
        var info = Objetos.De(tipo);
        var a = new Articulo { tipo = tipo, vender = vender };
        var f = Componentes.FilaLista();
        f.style.minHeight = 56f;
        f.Add(Iconos.Crear(info.icono, 30f, info.color));
        var col = Estilo.Columna(); col.style.width = 200f; col.style.marginLeft = 10f; col.pickingMode = PickingMode.Ignore;
        var n = Estilo.Etiqueta(info.nombre, Estilo.TamTexto, Estilo.Texto, Estilo.FuenteNegrita); n.pickingMode = PickingMode.Ignore;
        col.Add(n);
        a.tiene = Estilo.Pequena(""); col.Add(a.tiene);
        f.Add(col);
        var colP = Estilo.Columna(); colP.style.width = 120f; colP.pickingMode = PickingMode.Ignore;
        a.unidad = Estilo.Etiqueta("", Estilo.TamTextoChico, Estilo.Oro, Estilo.FuenteMedia); colP.Add(a.unidad);
        a.etiqueta = Estilo.Pequena(""); colP.Add(a.etiqueta);
        f.Add(colP);
        a.cantidad = new Componentes.Contador(1, 1, 999);
        a.cantidad.alCambiar = _ => { Mercader m = M; Inventario inv = Inv; if (m != null && inv != null) Pintar(a, m, inv, inv.Cantidad(Inventario.Oro)); };
        f.Add(a.cantidad);
        a.total = Estilo.Etiqueta("", Estilo.TamTexto, Estilo.Oro, Estilo.FuenteNegrita);
        a.total.style.width = 90f; a.total.style.unityTextAlign = TextAnchor.MiddleRight; a.total.style.marginLeft = 10f;
        f.Add(a.total);
        a.boton = Componentes.Boton(vender ? "Vender" : "Comprar", () => Hacer(a), vender ? "balanza" : "moneda", Componentes.Variante.Primario, 34f);
        a.boton.style.marginLeft = 10f; a.boton.style.width = 120f;
        f.Add(a.boton);
        Tooltip.Asignar(col, Objetos.Descripcion(tipo, 0));
        a.raiz = f;
        donde.Add(f);
        articulos.Add(a);
    }

    void Pintar(Articulo a, Mercader m, Inventario inv, int oroTengo)
    {
        int tengo = inv.Cantidad(a.tipo);
        a.tiene.text = "Llevas " + tengo;
        a.unidad.text = m.Unidad(a.tipo, a.vender).ToString("0.#") + " oro c/u";
        string e = m.Etiqueta(a.tipo);
        a.etiqueta.text = e == "" ? "precio normal" : e;
        a.etiqueta.style.color = e == "barato aquí" ? Estilo.Bien : e == "caro aquí" ? Estilo.Ambar : Estilo.TextoTenue;
        int max = a.vender ? tengo : (ModoCreativo.Activo ? 999 : m.MaxCompra(a.tipo, oroTengo));
        if (!a.vender && !Inventario.SinPeso(a.tipo)) max = Mathf.Min(max, inv.Espacio);   // lo que quepa en la mochila
        a.cantidad.Maximo = Mathf.Max(1, max);
        int n = a.cantidad.Valor;
        int total = m.Total(a.tipo, n, a.vender, false);
        a.total.text = (a.vender ? "+" : "−") + total + " oro";
        a.total.style.color = a.vender ? Estilo.Bien : (max >= n || ModoCreativo.Activo ? Estilo.Oro : Estilo.Mal);
        bool puede = max >= 1 && n <= max;
        a.boton.SetEnabled(puede);
        Componentes.CambiarTexto(a.boton, a.vender ? "Vender" : "Comprar");
        a.raiz.EnableInClassList("fila-lista--imposible", !puede);
    }

    void Hacer(Articulo a)
    {
        Mercader m = M; Inventario inv = Inv;
        if (m == null || inv == null) return;
        int n = a.cantidad.Valor;
        if (a.vender)
        {
            n = Mathf.Min(n, inv.Cantidad(a.tipo));
            if (n <= 0) { Notificaciones.Alerta("No llevas " + Objetos.Nombre(a.tipo).ToLower()); return; }
            int ganas = m.Total(a.tipo, n, true, true);
            inv.Quitar(a.tipo, n);
            inv.Fijar(Inventario.Oro, inv.Cantidad(Inventario.Oro) + ganas);
            Notificaciones.Mostrar("Vendiste " + n + " " + Objetos.Plural(a.tipo, n) + ": +" + ganas + " oro", Notificaciones.Tipo.Comercio, 4f, "moneda");
        }
        else
        {
            if (!Inventario.SinPeso(a.tipo) && n > inv.Espacio) { Notificaciones.Alerta("No te cabe en la mochila (" + inv.Carga + " / " + Inventario.Capacidad + ")"); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
            int cuesta = m.Total(a.tipo, n, false, false);
            if (!ModoCreativo.Activo && inv.Cantidad(Inventario.Oro) < cuesta) { Notificaciones.Alerta("Te falta oro: cuesta " + cuesta); Sonidos.Reproducir(Sonidos.Tipo.Error); return; }
            m.Total(a.tipo, n, false, true);
            if (!ModoCreativo.Activo) inv.Quitar(Inventario.Oro, cuesta);
            inv.Fijar(a.tipo, inv.Cantidad(a.tipo) + n);
            Notificaciones.Mostrar("Compraste " + n + " " + Objetos.Plural(a.tipo, n) + (ModoCreativo.Activo ? " (gratis, creativo)" : ": −" + cuesta + " oro"), Notificaciones.Tipo.Comercio, 4f, Objetos.De(a.tipo).icono);
        }
        a.cantidad.Valor = 1;
        Actualizar();
    }
}
