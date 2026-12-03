using System;
using System.Collections.Generic;

namespace ArcoC.Simulador.Logica
{
    /// <summary>Una persona tal como viene en los bancos del servidor (metros, centro del haz en 0,0).</summary>
    [Serializable]
    public class PersonaJson
    {
        public string id;
        public string nombre;
        public float x;
        public float y;
        public bool delantal = true;
        public bool tiroides = true;
        public bool dosimetro = true;

        public PersonaEnSala AModelo() => new PersonaEnSala
        {
            Id = id,
            Nombre = string.IsNullOrEmpty(nombre) ? id : nombre,
            Posicion = new Pos(x, y),
            Delantal = delantal,
            Tiroides = tiroides,
            Dosimetro = dosimetro,
        };
    }

    [Serializable]
    public class RafagaJson
    {
        public float desde;
        public float segundos;
    }

    [Serializable]
    public class TareaJson
    {
        public float desde;
        public float hasta;
        public string texto;
    }

    /// <summary>Convierte los datos de los bancos al modelo de la sala (lo usan los juegos y las pruebas).</summary>
    public static class BancoSala
    {
        public static EstadoSala Sala(ArcoEnSala arco, IEnumerable<PersonaJson> personas)
        {
            var s = new EstadoSala { Arco = arco ?? new ArcoEnSala() };
            if (personas != null)
                foreach (var p in personas)
                    if (p != null && !string.IsNullOrEmpty(p.id)) s.Personas.Add(p.AModelo());
            return s;
        }

        public static TramoDeCirugia Tramo(float duracion, bool grueso, bool empiezaContinuo, float lenteInicial, float lentePorSegundo,
            float umbralPersona, IEnumerable<RafagaJson> rafagas, IEnumerable<TareaJson> tareas)
        {
            var t = new TramoDeCirugia
            {
                Duracion = duracion > 0 ? duracion : 36,
                PacienteGrueso = grueso,
                EmpiezaContinuo = empiezaContinuo,
                LenteInicialMsv = lenteInicial,
                LentePorSegundoMsv = lentePorSegundo,
                UmbralPersonaUSv = umbralPersona > 0 ? umbralPersona : 20,
            };
            if (rafagas != null) foreach (var r in rafagas) if (r != null && r.segundos > 0) t.Rafagas.Add(new Rafaga(r.desde, r.segundos));
            if (tareas != null) foreach (var x in tareas) if (x != null && x.hasta > x.desde) t.Tareas.Add(new TareaAyudante(x.desde, x.hasta, x.texto ?? "alcanzar el campo"));
            return t;
        }
    }
}
