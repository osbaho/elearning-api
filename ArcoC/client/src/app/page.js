import Link from 'next/link';
import CArmScene from '../components/CArmScene';
import ContactEmailLink from '../components/ContactEmailLink';
import SiteFooter from '../components/SiteFooter';
import { courseModules } from '../lib/courseConfig';

// Cifras del curso. Si cambian, cambiarlas también aquí: horas en COURSE_HOURS
// (server/config/curriculum.js) y examen en server/config/examRules.js.
const HOURS = { virtual: 6, practical: 2, total: 8 };
const EXAM = { questions: 10, bank: 50, passPercent: 90, minutes: 30 };

const STEPS = [
  {
    title: 'Ves un video corto',
    text: 'Cada tema empieza con un video de unos 3 minutos. La primera vez se ve completo, sin adelantar.',
  },
  {
    title: 'Lo practicas en un minijuego',
    text: 'Al terminar el video se abre su minijuego: un caso clínico donde mueves el equipo, eliges la técnica y proteges al personal. La partida con puntos es una sola; después puedes practicar libre.',
  },
  {
    title: 'Avanzas por los cinco módulos',
    text: '15 videos y 15 minijuegos, en orden. La plataforma guarda dónde quedaste, también si cambias de equipo.',
  },
  {
    title: 'Presentas el examen final',
    text: `${EXAM.questions} preguntas tomadas de un banco de ${EXAM.bank}, en ${EXAM.minutes} minutos. Apruebas con ${EXAM.passPercent} %. Se supervisa con la cámara o, si no autorizas el dato biométrico, por videollamada con un auditor.`,
  },
  {
    title: 'Haces la práctica presencial',
    text: `${HOURS.practical} horas en el simulador de realidad virtual, con un auditor que registra tu resultado.`,
  },
  {
    title: 'Recibes tu constancia',
    text: 'Lleva un código que cualquier persona puede verificar en línea.',
  },
];

/** «Módulo 2: Riesgos y Dosis» → «Riesgos y dosis»; los títulos de pasos pierden su prefijo. */
const moduleName = (title) => title.replace(/^Módulo \d+:\s*/, '');
const stepName = (title) => title.replace(/^(Video|Minijuego) \d+:\s*/, '');

export default function Home() {
  return (
    <div className="landing">
      <header className="modern-header">
        <div className="header-inner">
          <Link href="/" className="header-logo">🏥 C-Arm Master</Link>
          <nav className="header-nav" aria-label="Navegación principal">
            <a href="#como-funciona" className="nav-hide-mobile">Cómo funciona</a>
            <a href="#modulos" className="nav-hide-mobile">Módulos</a>
            <a href="#instituciones" className="nav-hide-mobile">Instituciones</a>
            <Link href="/login" className="header-nav-cta">Iniciar sesión</Link>
          </nav>
        </div>
      </header>

      <main id="contenido" tabIndex={-1}>
        <section className="landing-hero" aria-labelledby="landing-title">
          <div className="landing-hero-inner">
            <div className="landing-hero-copy">
              <h1 id="landing-title">Aprende a manejar el arco en C antes de entrar al quirófano</h1>
              <p className="landing-lead">
                Un curso virtual para el equipo quirúrgico: videos cortos, un minijuego después de cada video y un
                examen final supervisado. Practicas la posición del equipo, la técnica y la protección del personal
                sin exponer a nadie a radiación.
              </p>
              <div className="landing-actions">
                <Link href="/login" className="btn btn-primary">Iniciar sesión</Link>
                <a href="#instituciones" className="btn btn-secondary">Llevar el curso a mi institución</a>
              </div>
              <p className="landing-note">
                El acceso lo da tu institución. Si ya te inscribieron, revisa tu correo para activar la cuenta.
              </p>
            </div>
            <CArmScene />
          </div>
        </section>

        <section id="como-funciona" className="landing-section" aria-labelledby="como-funciona-title">
          <div className="landing-container">
            <h2 id="como-funciona-title" className="landing-h2">Cómo avanzas en el curso</h2>
            <p className="landing-intro">
              Todo va en orden: cada paso se abre cuando terminas el anterior.
            </p>
            <ol className="landing-steps">
              {STEPS.map((step) => (
                <li key={step.title} className="landing-step">
                  <h3>{step.title}</h3>
                  <p>{step.text}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        <section id="modulos" className="landing-section landing-section-alt" aria-labelledby="modulos-title">
          <div className="landing-container">
            <h2 id="modulos-title" className="landing-h2">Los cinco módulos</h2>
            <p className="landing-intro">
              De la física del haz a las proyecciones de cada segmento del cuerpo. Abre un módulo para ver sus
              videos y minijuegos.
            </p>
            <ol className="landing-modules">
              {courseModules.map((mod) => {
                const videos = mod.items.filter((item) => item.type === 'video');
                const games = mod.items.filter((item) => item.type !== 'video');
                return (
                  <li key={mod.id} className="landing-module">
                    <details>
                      <summary>
                        <span className="landing-module-number" aria-hidden="true">{mod.id}</span>
                        <span className="landing-module-title">{moduleName(mod.title)}</span>
                        <span className="landing-module-count">3 videos y 3 minijuegos</span>
                      </summary>
                      <div className="landing-module-body">
                        <div>
                          <h3>Videos</h3>
                          <ul>
                            {videos.map((item) => <li key={item.key}>{stepName(item.title)}</li>)}
                          </ul>
                        </div>
                        <div>
                          <h3>Minijuegos</h3>
                          <ul>
                            {games.map((item) => <li key={item.key}>{stepName(item.title)}</li>)}
                          </ul>
                        </div>
                      </div>
                    </details>
                  </li>
                );
              })}
            </ol>
          </div>
        </section>

        <section className="landing-section" aria-labelledby="ficha-title">
          <div className="landing-container landing-spec-wrap">
            <h2 id="ficha-title" className="landing-h2">Ficha del curso</h2>
            <dl className="landing-spec">
              <div>
                <dt>Dirigido a</dt>
                <dd>Instrumentación quirúrgica, tecnología en radiología, enfermería de quirófano, residentes y cirujanos que trabajan con fluoroscopia.</dd>
              </div>
              <div>
                <dt>Duración</dt>
                <dd>{HOURS.total} horas: {HOURS.virtual} virtuales, a tu ritmo, y {HOURS.practical} de práctica presencial.</dd>
              </div>
              <div>
                <dt>Contenido</dt>
                <dd>5 módulos con 15 videos, 15 minijuegos y lecturas de apoyo en PDF.</dd>
              </div>
              <div>
                <dt>Evaluación</dt>
                <dd>Examen de {EXAM.questions} preguntas; se aprueba con {EXAM.passPercent} %.</dd>
              </div>
              <div>
                <dt>Dónde se ve</dt>
                <dd>En el navegador, sin instalar nada. Recomendamos computador o tableta; en el teléfono funciona, pero los minijuegos se ven pequeños.</dd>
              </div>
              <div>
                <dt>Tipo de formación</dt>
                <dd id="landing-informal-education">Educación informal (Decreto 1075 de 2015). La constancia no conduce a título ni a certificado de aptitud ocupacional.</dd>
              </div>
              <div>
                <dt>Referencias</dt>
                <dd>Resolución 1811 de 2025 del Ministerio de Salud de Colombia y recomendaciones de la ICRP. Es un curso de operación del equipo: no es el curso de protección radiológica que exige esa resolución.</dd>
              </div>
            </dl>
          </div>
        </section>

        <section id="instituciones" className="landing-section landing-contact" aria-labelledby="instituciones-title">
          <div className="landing-container landing-contact-inner">
            <div>
              <h2 id="instituciones-title" className="landing-h2">El curso para tu equipo</h2>
              <p>
                El curso se contrata por institución. Inscribes a tu personal por promociones, sigues el avance de
                cada persona y descargas los reportes de la promoción.
              </p>
            </div>
            <div className="landing-contact-actions">
              <ContactEmailLink className="btn btn-primary" />
              <Link href="/login" className="btn btn-secondary">Iniciar sesión</Link>
            </div>
          </div>
        </section>
      </main>

      <SiteFooter />
    </div>
  );
}
