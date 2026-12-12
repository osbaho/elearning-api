using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine.TextCore.LowLevel;

namespace ArcoC.Simulador.Pruebas
{
    /// <summary>
    /// Todo carácter que muestran los juegos tiene que poder dibujarse. Si la fuente no lo tiene, TextMeshPro pone
    /// un cuadro vacío en su lugar, y eso ya pasó dos veces (●, ✓ y ≥ en el build web; ◀ y ▶ en el dictado).
    /// Junta los caracteres no ASCII de las cadenas del código de los juegos (Assets/Simulador y Assets/Plataforma,
    /// sin Editor ni Pruebas) y de los bancos de casos del servidor, que llegan al juego como texto, y los busca en
    /// la fuente por defecto de TMP: su atlas, sus respaldos y el TTF de los respaldos dinámicos.
    /// </summary>
    public class FuenteTests
    {
        static readonly string[] CarpetasDeCodigo = { "Assets/Simulador", "Assets/Plataforma" };

        // En el monorrepo; el proyecto de Unity suelto no la tiene y entonces solo revisa el código
        const string CarpetaDeCasos = "../ArcoC/server/config/simulatorCases";

        [Test]
        public void TodoCaracterQueMuestranLosJuegosTieneGlifo()
        {
            var usados = new SortedDictionary<int, string>(); // código → primer archivo donde aparece
            foreach (string carpeta in CarpetasDeCodigo)
            {
                foreach (string archivo in Directory.GetFiles(carpeta, "*.cs", SearchOption.AllDirectories))
                {
                    string ruta = archivo.Replace('\\', '/');
                    if (ruta.Contains("/Editor/") || ruta.Contains("/Pruebas/")) continue;
                    Juntar(Cadenas(File.ReadAllText(archivo, Encoding.UTF8)), ruta, usados);
                }
            }
            if (Directory.Exists(CarpetaDeCasos))
            {
                foreach (string archivo in Directory.GetFiles(CarpetaDeCasos, "*.json"))
                    Juntar(SinEscapes(File.ReadAllText(archivo, Encoding.UTF8)), archivo.Replace('\\', '/'), usados);
            }
            else
            {
                TestContext.WriteLine($"Sin {CarpetaDeCasos}: solo se revisa el código.");
            }
            // Si no encuentra ninguno, lo más probable es que cambiaron las carpetas y la prueba ya no mira nada
            Assert.That(usados.Count, Is.GreaterThan(20), "Muy pocos caracteres no ASCII: ¿cambiaron las carpetas de los juegos?");

            TMP_FontAsset fuente = TMP_Settings.defaultFontAsset;
            Assert.That(fuente, Is.Not.Null, "TMP Settings no tiene fuente por defecto.");
            var faltan = new List<string>();
            foreach (var par in usados)
            {
                if (!TieneGlifo(fuente, (uint)par.Key, new HashSet<TMP_FontAsset>(), true))
                    faltan.Add($"U+{par.Key:X4} «{Caracter(par.Key)}» ({par.Value})");
            }
            Assert.That(faltan, Is.Empty,
                $"{fuente.name} y sus respaldos no tienen estos caracteres; TMP los mostraría como un cuadro vacío:\n"
                + string.Join("\n", faltan));
        }

        [Test]
        public void LasCadenasSeLeenSinComentariosYConEscapes()
        {
            string codigo = "// «comentario»\nvar a = \"→ \\u25CF\"; /* ≈ */ char b = '\\''; var c = @\"dice \"\"≥\"\"\"; var d = $\"{x} ■\";";
            string cadenas = Cadenas(codigo);
            StringAssert.Contains("→", cadenas);
            StringAssert.Contains("●", cadenas);
            StringAssert.Contains("≥", cadenas);
            StringAssert.Contains("■", cadenas);
            StringAssert.DoesNotContain("«", cadenas);
            StringAssert.DoesNotContain("≈", cadenas);
        }

        /// <summary>Busca el carácter como TMP: en el atlas, en el TTF si la fuente es dinámica y en los respaldos.</summary>
        static bool TieneGlifo(TMP_FontAsset fuente, uint codigo, HashSet<TMP_FontAsset> vistas, bool principal)
        {
            if (fuente == null || !vistas.Add(fuente)) return false;
            if (fuente.characterLookupTable.ContainsKey(codigo)) return true;
            if (fuente.atlasPopulationMode == AtlasPopulationMode.Dynamic && fuente.sourceFontFile != null
                && FontEngine.LoadFontFace(fuente.sourceFontFile, 90) == FontEngineError.Success
                && FontEngine.TryGetGlyphWithUnicodeValue(codigo, GlyphLoadFlags.LOAD_NO_BITMAP, out var glifo)
                && glifo.index != 0)
                return true;
            var respaldos = new List<TMP_FontAsset>();
            if (fuente.fallbackFontAssetTable != null) respaldos.AddRange(fuente.fallbackFontAssetTable);
            if (principal && TMP_Settings.fallbackFontAssets != null) respaldos.AddRange(TMP_Settings.fallbackFontAssets);
            foreach (TMP_FontAsset respaldo in respaldos)
            {
                if (TieneGlifo(respaldo, codigo, vistas, false)) return true;
            }
            return false;
        }

        static void Juntar(string texto, string archivo, SortedDictionary<int, string> usados)
        {
            for (int i = 0; i < texto.Length; i++)
            {
                int codigo = texto[i];
                if (char.IsHighSurrogate(texto[i]) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
                {
                    codigo = char.ConvertToUtf32(texto[i], texto[i + 1]);
                    i++;
                }
                if (codigo >= 128 && !usados.ContainsKey(codigo)) usados[codigo] = Path.GetFileName(archivo);
            }
        }

        /// <summary>
        /// El contenido de las cadenas y caracteres literales de un archivo C#, sin los comentarios y con las
        /// secuencias \u, \U y \x ya convertidas. No es un analizador completo: dentro de una interpolación con otra
        /// cadena puede cortar antes de tiempo, y entonces deja de mirar algún carácter, pero nunca toma un comentario.
        /// </summary>
        static string Cadenas(string codigo)
        {
            var sb = new StringBuilder();
            int n = codigo.Length;
            for (int i = 0; i < n; i++)
            {
                char c = codigo[i];
                if (c == '/' && i + 1 < n && codigo[i + 1] == '/')
                {
                    while (i < n && codigo[i] != '\n') i++;
                }
                else if (c == '/' && i + 1 < n && codigo[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < n && !(codigo[i] == '*' && codigo[i + 1] == '/')) i++;
                    i++;
                }
                else if (c == '"' || c == '\'')
                {
                    bool literal = c == '"' && i > 0 && (codigo[i - 1] == '@' || (codigo[i - 1] == '$' && i > 1 && codigo[i - 2] == '@'));
                    for (i++; i < n; i++)
                    {
                        char d = codigo[i];
                        if (d == c)
                        {
                            if (literal && i + 1 < n && codigo[i + 1] == c) { sb.Append(c); i++; continue; }
                            break;
                        }
                        if (d == '\\' && !literal && i + 1 < n)
                        {
                            char e = codigo[i + 1];
                            int cifras = e == 'u' ? 4 : e == 'U' ? 8 : e == 'x' ? 4 : 0;
                            if (cifras > 0)
                            {
                                int largo = 0;
                                while (largo < cifras && i + 2 + largo < n && Uri.IsHexDigit(codigo[i + 2 + largo])) largo++;
                                if (largo > 0) sb.Append(Caracter(Convert.ToInt32(codigo.Substring(i + 2, largo), 16)));
                                i += 1 + largo;
                            }
                            else
                            {
                                i++;
                            }
                            continue;
                        }
                        sb.Append(d);
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>El texto de un código; una mitad suelta de un par sustituto o un valor fuera de Unicode queda tal cual.</summary>
        static string Caracter(int codigo) =>
            codigo > 0x10FFFF ? "?" : codigo >= 0xD800 && codigo <= 0xDFFF ? ((char)codigo).ToString() : char.ConvertFromUtf32(codigo);

        static string SinEscapes(string json) =>
            Regex.Replace(json, @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());
    }
}
