using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcoC.Simulador.Logica;
using NUnit.Framework;
using UnityEngine;

namespace ArcoC.Simulador.Pruebas
{
    public class EscannerTests
    {
        private static string[] C(List<(string codigo, string mensaje)> l) => l.Select(e => e.codigo).ToArray();

        [Test]
        public void RetirarExigeSenalarLaGrietaYColgarUnoFisuradoEsError()
        {
            var e = new EscannerBlindaje(new[] { new DelantalQc(false), new DelantalQc(true, 0.2f, 0.1f, 30f, sutil: true) }, false);
            var r = e.Retirar();
            Assert.IsFalse(r.ok); Assert.IsNull(r.codigo, "sin marca no se juzga");
            e.Marcar(0f, 0f);
            Assert.AreEqual(EscannerBlindaje.SanoDescartado, e.Retirar().codigo);
            Assert.IsTrue(e.Colgar().ok);

            Assert.AreEqual(EscannerBlindaje.GrietaOmitida, e.Colgar().codigo);
            e.Marcar(-0.6f, -0.6f);
            Assert.AreEqual(EscannerBlindaje.GrietaOmitida, e.Retirar().codigo, "marca lejos de la grieta");
            e.Marcar(0.25f, 0.13f);
            Assert.IsTrue(e.Retirar().ok);
            Assert.IsTrue(e.ControlCalidadTerminado);
        }

        [Test]
        public void ElVestidoDependeDeLaGestacion()
        {
            var sin = new EscannerBlindaje(new DelantalQc[0], hayGestante: false);
            var bien = new Dictionary<string, string> { [EscannerBlindaje.Collar] = EscannerBlindaje.Cuello, [EscannerBlindaje.Dosimetro1] = EscannerBlindaje.Solapa };
            Assert.IsEmpty(sin.EvaluarVestido(true, bien));
            CollectionAssert.AreEqual(new[] { EscannerBlindaje.TiroidesSinDesinfectar }, C(sin.EvaluarVestido(false, bien)));
            var abdomen = new Dictionary<string, string>(bien) { [EscannerBlindaje.Dosimetro2] = EscannerBlindaje.AbdomenBajo };
            CollectionAssert.AreEqual(new[] { EscannerBlindaje.DosimetroFetalMal }, C(sin.EvaluarVestido(true, abdomen)), "sin gestación sobra el segundo");

            var con = new EscannerBlindaje(new DelantalQc[0], hayGestante: true);
            CollectionAssert.AreEquivalent(new[] { EscannerBlindaje.SinDobleDelantal, EscannerBlindaje.DosimetroFetalMal }, C(con.EvaluarVestido(true, bien)));
            var completo = new Dictionary<string, string>(abdomen) { [EscannerBlindaje.DelantalExtra] = EscannerBlindaje.Tronco };
            Assert.IsEmpty(con.EvaluarVestido(true, completo));
        }

        [Test]
        public void LaTelaDrfVaDetrasEnLaRoiYFueraEnAmbasCaras()
        {
            Assert.IsEmpty(EscannerBlindaje.EvaluarDrf(new[] { EscannerBlindaje.DetrasRoi, EscannerBlindaje.DetrasFuera, EscannerBlindaje.AdelanteFuera }));
            Assert.AreEqual(1, EscannerBlindaje.EvaluarDrf(new[] { EscannerBlindaje.DetrasRoi, EscannerBlindaje.DetrasFuera, EscannerBlindaje.AdelanteFuera, EscannerBlindaje.AdelanteRoi }).Count, "las cuatro piezas puestas: sobra adelante en la ROI");
            Assert.AreEqual(2, EscannerBlindaje.EvaluarDrf(new[] { EscannerBlindaje.AdelanteRoi, EscannerBlindaje.DetrasFuera, EscannerBlindaje.AdelanteFuera }).Count);
        }

        [System.Serializable] private class Grieta { public bool cracked; public float crackX, crackY, crackAngle; public bool subtle; }
        [System.Serializable] private class CasoJson { public string id; public bool pregnantStaff; public Grieta[] aprons; }
        [System.Serializable] private class Banco { public CasoJson[] cases; }

        [Test]
        public void ElBancoTraeGrietasDentroDelDelantalYAlgunasSutiles()
        {
            var ruta = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ArcoC/server/config/simulatorCases/m2_s2.json"));
            Assume.That(File.Exists(ruta), "el banco del servidor está junto al proyecto Unity en el monorrepo");
            var banco = JsonUtility.FromJson<Banco>(File.ReadAllText(ruta));
            int sutiles = 0;
            foreach (var c in banco.cases)
                foreach (var a in c.aprons.Where(a => a.cracked))
                {
                    Assert.That(Mathf.Abs(a.crackX), Is.LessThanOrEqualTo(0.3f), c.id);
                    Assert.That(Mathf.Abs(a.crackY), Is.LessThanOrEqualTo(0.5f), c.id);
                    if (a.subtle) sutiles++;
                }
            Assert.GreaterOrEqual(sutiles, 2);
            Assert.AreEqual(2, banco.cases.Select(c => c.pregnantStaff).Distinct().Count());
        }
    }
}
