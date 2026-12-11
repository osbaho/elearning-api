using System;

namespace CArmSimulator.Data
{
    /// <summary>
    /// Detalle de un error del estudiante en una partida: qué hizo mal y en qué segundo.
    /// Viaja a la plataforma ArcoC en PhaseResultMessage.errors (contrato con la API: no renombrar).
    /// </summary>
    [Serializable]
    public class ErrorEntry
    {
        public string code;
        public string message;
        public float atSeconds;
        // Caso clínico de la partida en el que ocurrió (vacío si el minijuego no usa casos)
        public string caseId;
    }
}
