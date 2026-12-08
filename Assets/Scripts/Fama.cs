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
        Sumar(p, "Pirata hundido");
    }

    // Lo llama IABarco cuando un barco pirata se queda sin tripulación (capturado).
    // Cuenta igual que hundirlo si fue cerca de ti (tu espada, tus marineros o tus cañones lo vaciaron).
    public static void Capturado(IABarco ia)
    {
        Personaje p = Personaje.Instancia;
        if (ia == null || p == null) return;
        if ((ia.transform.position - p.transform.position).sqrMagnitude > 400f * 400f) return;   // lejos: no fue cosa tuya
        Sumar(p, "Pirata capturado");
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

    public static void Fijar(int n) => Hundidos = Mathf.Clamp(n, 0, 100000);
    public static void Reiniciar() => Hundidos = 0;
}
