using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArcoC.Simulador.Nucleo
{
    /// <summary>
    /// Qué pasos del curso ya tienen su minijuego nuevo. Mientras dura la migración (docs/rediseno_minijuegos.md,
    /// etapas F1–F5), un paso que no está aquí se abre en su escena antigua (ModuloNN), así la plataforma
    /// nunca se queda sin minijuego.
    ///
    /// Los juegos de desarrollo (pruebas del núcleo) solo existen en el editor y en builds de desarrollo, y
    /// sus ids no siguen el patrón mX_sY, así que no se pueden pedir desde la URL de la plataforma.
    /// </summary>
    public static class RegistroDeJuegos
    {
        public sealed class Entrada
        {
            public string Paso;
            public string Nombre;
            public bool SoloDesarrollo;
            public Func<GameObject, JuegoBase> Crear;
        }

        private static readonly List<Entrada> entradas = new List<Entrada>
        {
            new Entrada
            {
                Paso = "m1_s1",
                Nombre = "Sala Segura",
                Crear = go => go.AddComponent<Juegos.M1.JuegoSalaSegura>(),
            },
            new Entrada
            {
                Paso = "m2_s1",
                Nombre = "Centinela Dosimétrico",
                Crear = go => go.AddComponent<Juegos.M2.JuegoCentinelaDosimetrico>(),
            },
            new Entrada
            {
                Paso = "m2_s3",
                Nombre = "Zona Segura 5-P",
                Crear = go => go.AddComponent<Juegos.M2.JuegoZonaSegura>(),
            },
            new Entrada
            {
                Paso = "m1_s2",
                Nombre = "Control del Haz",
                Crear = go => go.AddComponent<Juegos.M1.JuegoControlDelHaz>(),
            },
            new Entrada
            {
                Paso = "m1_s3",
                Nombre = "Comando Isocentro",
                Crear = go => go.AddComponent<Juegos.M1.JuegoComandoIsocentro>(),
            },
            new Entrada
            {
                Paso = "m3_s3",
                Nombre = "Navegador del Arco",
                Crear = go => go.AddComponent<Juegos.M3.JuegoNavegadorDelArco>(),
            },
            new Entrada { Paso = "m2_s2", Nombre = "Escáner de Blindaje", Crear = go => go.AddComponent<Juegos.M2.JuegoEscannerBlindaje>() },
            new Entrada { Paso = "m3_s1", Nombre = "Arquitecto del Haz", Crear = go => go.AddComponent<Juegos.M3.JuegoArquitectoDelHaz>() },
            new Entrada { Paso = "m3_s2", Nombre = "Maestro de Consola", Crear = go => go.AddComponent<Juegos.M3.JuegoMaestroDeConsola>() },
            new Entrada { Paso = "m4_s1", Nombre = "Estación Cadera", Crear = go => go.AddComponent<Juegos.M4.JuegoEstacionCadera>() },
            new Entrada { Paso = "m4_s2", Nombre = "Ortogonalidad y Láser", Crear = go => go.AddComponent<Juegos.M4.JuegoOrtogonalidadLaser>() },
            new Entrada { Paso = "m4_s3", Nombre = "Mortaja y Barrido 3D", Crear = go => go.AddComponent<Juegos.M4.JuegoMortajaBarrido3D>() },
            new Entrada { Paso = "m5_s1", Nombre = "Hombro y Codo", Crear = go => go.AddComponent<Juegos.M5.JuegoHombroYCodo>() },
            new Entrada { Paso = "m5_s2", Nombre = "Muñeca y Manos Fuera del Haz", Crear = go => go.AddComponent<Juegos.M5.JuegoMunecaMiniArco>() },
            new Entrada { Paso = "m5_s3", Nombre = "Desafío Espinal", Crear = go => go.AddComponent<Juegos.M5.JuegoDesafioEspinal>() },
            new Entrada
            {
                Paso = "dev_nucleo",
                Nombre = "Prueba del núcleo (desarrollo)",
                SoloDesarrollo = true,
                Crear = go => go.AddComponent<Juegos.Dev.JuegoPruebaNucleo>(),
            },
        };

        private static bool DesarrolloPermitido => Application.isEditor || Debug.isDebugBuild;

        public static IEnumerable<Entrada> Disponibles()
        {
            foreach (var e in entradas)
                if (!e.SoloDesarrollo || DesarrolloPermitido) yield return e;
        }

        public static Entrada Buscar(string paso)
        {
            if (string.IsNullOrEmpty(paso)) return null;
            foreach (var e in Disponibles())
                if (e.Paso == paso) return e;
            return null;
        }

        public static bool Tiene(string paso) => Buscar(paso) != null;
    }
}
