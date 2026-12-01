'use client';

import { useState, useEffect, useCallback, useRef } from 'react';
import { useRouter } from 'next/navigation';
import { useProctoring } from '../../../hooks/useProctoring';
import { useAuth } from '../../../context/AuthContext';
import ReportProblemButton from '../../../components/ReportProblemButton';
import { useToast } from '../../../context/ToastContext';
import useSWR from 'swr';
import Link from 'next/link';
import { ALL_STEPS } from '../../../lib/courseConfig';

// Igual que el servidor (courseIncompleteMessage en server/routes/exam.js): el curso completo solo se exige en
// producción; en desarrollo las pruebas llegan al examen sin recorrer los 30 pasos.
const REQUIRES_COMPLETE_COURSE = process.env.NODE_ENV === 'production';

const OPTION_KEYS = ['a', 'b', 'c', 'd'];
const OPTION_LABEL = { a: 'A', b: 'B', c: 'C', d: 'D' };

// A-12: Module-level fetcher. Una respuesta de error (403 curso incompleto, 409 sin intento,
// 429 límite de peticiones, sesión vencida…) se lanza como error con el mensaje del servidor:
// nunca debe llegar a la UI como si fuera la lista de preguntas.
const fetcher = async (url) => {
  const res = await fetch(url, { credentials: 'include' });
  let data = null;
  try { data = await res.json(); } catch { /* respuesta sin cuerpo JSON */ }
  if (!res.ok) {
    throw new Error(data?.error || `No se pudieron cargar las preguntas (error ${res.status}).`);
  }
  return Array.isArray(data) ? data : [];
};

/** mm:ss del tiempo restante (nunca negativo). */
function formatRemaining(ms) {
  const total = Math.max(0, Math.ceil(ms / 1000));
  return `${String(Math.floor(total / 60)).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`;
}

export default function ExamPage() {
  const router = useRouter();
  const { user, setUser, loading, checkSession } = useAuth();
  const { addToast } = useToast();
  const [examStarted, setExamStarted] = useState(false);
  const [answers, setAnswers] = useState({});
  const [score, setScore] = useState(null);
  const [eliminatedOptions, setEliminatedOptions] = useState({});
  const [submitError, setSubmitError] = useState(null);
  const [downloadingCert, setDownloadingCert] = useState(false);
  const [startingExam, setStartingExam] = useState(false);
  const [startError, setStartError] = useState(null);
  const [attemptInfo, setAttemptInfo] = useState(null);
  // Hora límite del intento (la fija el servidor en /start-exam) y reloj de la cuenta regresiva
  const [deadlineAt, setDeadlineAt] = useState(null);
  const [nowMs, setNowMs] = useState(() => Date.now());
  const [timeUp, setTimeUp] = useState(false);
  const optionRefs = useRef({});
  const autoSubmittedRef = useRef(false);

  const completedModules = user?.completedModules || [];
  const alreadyCompleted = completedModules.includes('exam');
  const completedCourseSteps = ALL_STEPS.filter((key) => completedModules.includes(key)).length;
  const courseIncomplete = REQUIRES_COMPLETE_COURSE && completedCourseSteps < ALL_STEPS.length;

  // Reglas vigentes del examen: las define el servidor (server/config/examRules.js → /student/me)
  const examRules = user?.exam;
  const passScore = examRules?.passScore ?? 90;
  const maxAttempts = examRules?.maxAttempts ?? 3;
  const wildcardCost = examRules?.wildcardCost ?? 100;
  const attemptsLeft = examRules?.attemptsLeft;
  const noAttemptsLeft = attemptsLeft === 0;
  // Modalidad sin dato biométrico: el auditor supervisa por videollamada y el coordinador abre el examen
  const isVideoCallExam = user?.examModality === 'video_call';
  const videoCall = user?.videoCall || null;
  const formatWhen = (iso) => (iso ? new Date(iso).toLocaleString('es-CO', { dateStyle: 'long', timeStyle: 'short' }) : '');

  const { videoRef, isModelLoaded, faceDetected, isFaceMatch, examSuspended, proctoringWarning, webcamError, isMockMode, startProctoring, confirmSupervision, stopProctoring } = useProctoring();

  // Las preguntas pertenecen al intento que abre /start-exam: solo se piden con el examen iniciado
  const {
    data: questions = [],
    error: questionsError,
    isLoading: loadingQuestions,
    mutate: reloadQuestions,
  } = useSWR(
    examStarted && !alreadyCompleted ? `${process.env.NEXT_PUBLIC_API_URL}/questions` : null,
    fetcher,
    { revalidateOnFocus: false, dedupingInterval: 3600000, shouldRetryOnError: false }
  );

  // ── Load state from sessionStorage ────────────────────────────────────────
  useEffect(() => {
    if (typeof window !== 'undefined') {
      const savedAnswers = sessionStorage.getItem('exam_answers');
      // eslint-disable-next-line react-hooks/set-state-in-effect
      if (savedAnswers) try { setAnswers(JSON.parse(savedAnswers)); } catch (e) {}
      
      const savedElim = sessionStorage.getItem('exam_eliminated');
      if (savedElim) try { setEliminatedOptions(JSON.parse(savedElim)); } catch (e) {}
    }
  }, []);

  useEffect(() => {
    sessionStorage.setItem('exam_answers', JSON.stringify(answers));
  }, [answers]);

  // Respuestas y comodines restaurados de sessionStorage solo valen para las preguntas de este intento
  useEffect(() => {
    if (questions.length === 0) return;
    const ids = new Set(questions.map(q => String(q.id)));
    const prune = (obj) => {
      const kept = Object.fromEntries(Object.entries(obj).filter(([id]) => ids.has(id)));
      return Object.keys(kept).length === Object.keys(obj).length ? obj : kept;
    };
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setAnswers(prune);
    // Comodines ya usados en el intento según el servidor (sobreviven a otro navegador o dispositivo)
    const fromServer = Object.fromEntries(
      questions.filter(q => Array.isArray(q.eliminated_options)).map(q => [String(q.id), q.eliminated_options])
    );
    setEliminatedOptions(prev => ({ ...prune(prev), ...fromServer }));
  }, [questions]);

  useEffect(() => {
    sessionStorage.setItem('exam_eliminated', JSON.stringify(eliminatedOptions));
  }, [eliminatedOptions]);

  const [focusLossWarning, setFocusLossWarning] = useState(false);

  // ── Detección de pérdida de foco (Anti-Trampa) ──────────────────────────
  useEffect(() => {
    if (!examStarted || examSuspended || score !== null) return;

    const handleFocusLoss = async () => {
      setFocusLossWarning(true);
      try {
        await fetch(`${process.env.NEXT_PUBLIC_API_URL}/log-incident`, {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json'
          },
          credentials: 'include',
          body: JSON.stringify({
            type: 'FOCUS_LOSS',
            detail: 'Pestaña minimizada o cambio de ventana durante el examen'
          })
        });
      } catch (err) {
        console.error('Error logging focus loss:', err);
      }
    };

    const onVisibilityChange = () => {
      if (document.hidden) handleFocusLoss();
    };

    const onBlur = () => {
      handleFocusLoss();
    };

    document.addEventListener('visibilitychange', onVisibilityChange);
    window.addEventListener('blur', onBlur);

    return () => {
      document.removeEventListener('visibilitychange', onVisibilityChange);
      window.removeEventListener('blur', onBlur);
    };
  }, [examStarted, examSuspended, score]);

  // ── Tiempo máximo del intento ─────────────────────────────────────────────
  const remainingMs = deadlineAt ? Date.parse(deadlineAt) - nowMs : null;
  useEffect(() => {
    if (!examStarted || !deadlineAt || score !== null || timeUp) return;
    const timer = setInterval(() => setNowMs(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [examStarted, deadlineAt, score, timeUp]);

  const timeExpired = remainingMs !== null && remainingMs <= 0;

  // ── Stop webcam when navigating away ────────────────────────────────────
  useEffect(() => {
    return () => stopProctoring();
  }, [stopProctoring]);

  const handleStart = async () => {
    setStartingExam(true);
    setStartError(null);
    try {
      // 1. Cámara primero: si no funciona, no se consume un intento (la página muestra el aviso).
      //    Por videollamada la supervisa el auditor: no se usa la cámara de la plataforma.
      if (!isVideoCallExam) {
        const cameraReady = await startProctoring();
        if (!cameraReady) return;
      }

      // 2. Abrir el intento en el servidor (fija las preguntas y descuenta un intento)
      const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/start-exam`, {
        method: 'POST',
        credentials: 'include'
      });
      let data = null;
      try { data = await res.json(); } catch { /* sin cuerpo JSON */ }
      if (!res.ok) {
        stopProctoring();
        setStartError(data?.error || `No se pudo iniciar el examen (error ${res.status}).`);
        return;
      }
      setAttemptInfo({ used: data?.attemptsUsed, max: data?.maxAttempts });
      // El servidor solo califica un intento supervisado desde su inicio
      if (!isVideoCallExam) confirmSupervision();
      setDeadlineAt(data?.deadlineAt || null);
      setTimeUp(false);
      autoSubmittedRef.current = false;
      setExamStarted(true);
      // Actualiza el perfil (intentos usados) para que el curso muestre los intentos restantes
      checkSession();
    } catch (err) {
      console.error('Error starting exam:', err);
      stopProctoring();
      setStartError('Error de conexión al iniciar el examen.');
    } finally {
      setStartingExam(false);
    }
  };

  const handleOptionChange = (questionId, option) => {
    setAnswers(prev => ({ ...prev, [questionId]: option }));
  };

  const handleUseWildcard = async (questionId) => {
    if (user?.reservePoints < 100) {
      addToast('No tienes suficientes puntos de reserva (necesitas 100).', 'warning');
      return;
    }
    if (eliminatedOptions[questionId]) return;

    try {
      const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/use-wildcard`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json'
        },
        credentials: 'include',
        body: JSON.stringify({ question_id: questionId, cost: 100 })
      });
      const data = await res.json();
      if (res.ok) {
        setEliminatedOptions(prev => ({ ...prev, [questionId]: data.eliminate_options }));
        setUser(prev => ({ ...prev, reservePoints: data.reservePoints }));

        // Focus management: move focus to the first available option
        setTimeout(() => {
          const availableKeys = ['a', 'b', 'c', 'd'].filter(k => !data.eliminate_options.includes(k));
          if (availableKeys.length > 0 && optionRefs.current[questionId]?.[availableKeys[0]]) {
            optionRefs.current[questionId][availableKeys[0]].focus();
          }
        }, 50);
      } else {
        addToast(`Error: ${data.error}`, 'error');
      }
    } catch (err) {
      console.error(err);
      addToast('Error de red al usar el comodín', 'error');
    }
  };

  const handleSubmit = async ({ auto = false } = {}) => {
    // Validate all questions are answered
    const unanswered = questions.filter(q => !answers[q.id]);
    if (unanswered.length > 0) {
      if (!auto) addToast(`Debes responder todas las preguntas. Te faltan ${unanswered.length}.`, 'warning');
      return;
    }

    stopProctoring();
    setSubmitError(null);

    try {
      const formattedAnswers = questions.map(q => ({
        question_id: q.id,
        answer: answers[q.id]
      }));
      const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/submit-exam`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json'
        },
        credentials: 'include',
        body: JSON.stringify({ answers: formattedAnswers })
      });
      const data = await res.json();
      if (res.ok) {
        // Clear persisted exam session
        sessionStorage.removeItem('exam_answers');
        sessionStorage.removeItem('exam_eliminated');
        setScore(data.score);
        // Nota y estado de aprobación al día al volver al curso (sin recargar la página)
        checkSession();
      } else {
        setSubmitError(data.error || 'Error al enviar el examen.');
        // Intento cerrado sin calificar (tiempo agotado o sin supervisión continua): intentos al día
        if (['EXAM_EXPIRED', 'PROCTORING_MISSING', 'PROCTORING_GAP'].includes(data.code)) checkSession();
      }
    } catch (err) {
      console.error(err);
      setSubmitError('Error de conexión al enviar el examen.');
    }
  };

  // Al llegar a cero: se envía solo si todo está respondido; si no, el intento queda cerrado por tiempo.
  // Corre al cambiar timeExpired, con las respuestas de ese render.
  useEffect(() => {
    if (!timeExpired || score !== null || autoSubmittedRef.current) return;
    autoSubmittedRef.current = true;
    const complete = questions.length > 0 && questions.every(q => answers[q.id]);
    if (complete) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      handleSubmit({ auto: true });
    } else {
      setTimeUp(true);
      stopProctoring();
      checkSession();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [timeExpired, score]);

  const handleDownloadCert = async () => {
    try {
      setDownloadingCert(true);
      // A-03: No need for window guard — this is a click handler in a 'use client' component
      const res = await fetch(`${process.env.NEXT_PUBLIC_API_URL}/certificate`, {
        credentials: 'include'
      });
      if (res.ok) {
        const blob = await res.blob();
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `Certificado_CArmMaster_${user?.name?.replace(/\s+/g, '_') || 'Estudiante'}.pdf`;
        document.body.appendChild(a);
        a.click();
        a.remove();
        window.URL.revokeObjectURL(url);
        addToast('Certificado descargado exitosamente', 'success');
      } else {
        const data = await res.json();
        // A-02: Use addToast instead of blocking native alert()
        addToast(data.error || 'No se pudo generar el certificado.', 'error');
      }
    } catch (err) {
      console.error(err);
      // A-02: Use addToast instead of blocking native alert()
      addToast('Error de conexión al descargar el certificado.', 'error');
    } finally {
      setDownloadingCert(false);
    }
  };

  // ── If exam already completed, show previous score ────────────────────────
  if (alreadyCompleted && score === null) {
    const previousScore = user?.examScore ?? 0;
    const passed = previousScore >= passScore;
    return (
      <div className="container py-course text-center">
        <h1 className="title-lg">Evaluación Final</h1>
        <div className="card max-w-500 mx-auto">
          <div className={`result-score ${passed ? 'pass' : 'fail'}`}>{previousScore}%</div>
          <p className="result-label">
            {passed ? '✅ Ya aprobaste el curso.' : `❌ Necesitabas ${passScore}% para aprobar.`}
          </p>
          <p className="text-secondary mt-16 text-sm">
            El examen ya fue presentado y no puede repetirse.
          </p>
          <button className="btn btn-primary mt-16" onClick={() => router.push('/course')}>
            Volver al Curso
          </button>
        </div>
      </div>
    );
  }

  // ── Score screen ─────────────────────────────────────────────────────────
  if (score !== null) {
    const passed = score >= passScore;
    return (
      <div className="container py-course text-center animate-fade-in">
        <h2 className="title-lg">¡Examen Finalizado!</h2>
        <div id="result-screen" className="card max-w-500 mx-auto">
          <div id="result-score-display" className={`result-score ${passed ? 'pass' : 'fail'}`}>{score}%</div>
          <p className="result-label">{passed ? '✅ ¡Felicitaciones! Has aprobado el curso.' : `❌ Necesitas ${passScore}% para aprobar.`}</p>
          {!passed && attemptsLeft !== undefined && (
            <p id="result-attempts-left" className="text-secondary text-sm mt-8">
              {attemptsLeft > 0
                ? `Te ${attemptsLeft === 1 ? 'queda 1 intento' : `quedan ${attemptsLeft} intentos`}: puedes volver a presentarlo desde el curso.`
                : 'Ya no te quedan intentos. Contacta al administrador del curso.'}
            </p>
          )}
          {passed && user?.practical && user.practical.status !== 'approved' && (
            <p id="result-practical-pending" className="text-secondary text-sm mt-8">
              Para descargar tu certificado falta la práctica presencial en el simulador de realidad virtual. Tu coordinador la programa y registra el resultado.
            </p>
          )}
          {passed && (!user?.practical || user.practical.status === 'approved') && (
            <button
              className="btn btn-primary mt-16 w-full flex-center gap-8"
              onClick={handleDownloadCert}
              disabled={downloadingCert}
            >
              🎓 {downloadingCert ? 'Generando PDF...' : 'Descargar Certificado Oficial (PDF)'}
            </button>
          )}
          <button className="btn btn-secondary mt-12 w-full" onClick={() => router.push('/course')}>
            Volver al Curso
          </button>
        </div>
      </div>
    );
  }

  // ── Render ──────────────────────────────────────────────────────

  if (loading || !user) return null;

  // Modo revisión: el admin ve la página, pero no abre intentos (la API los rechaza)
  if (user.role === 'admin') {
    return (
      <div className="container py-course">
        <h1 className="title-lg">Evaluación Final</h1>
        <div className="card p-20 access-banner" id="exam-preview-notice" role="status">
          <strong>👁️ Modo revisión del administrador</strong>
          <p className="text-secondary text-sm mt-8">
            El examen no se presenta en este modo: abrir un intento consumiría un intento real y el proctoring
            necesita el registro biométrico de un estudiante. Para probarlo de punta a punta usa un estudiante de prueba.
          </p>
          <p className="text-secondary text-sm m-0">
            Reglas vigentes: {examRules?.questionCount ?? 10} preguntas por intento, {passScore}% para aprobar,
            {' '}{maxAttempts} intentos y comodín 50/50 por {wildcardCost} Puntos de Reserva.
          </p>
          <div className="flex gap-8 mt-16 flex-wrap">
            <button className="btn btn-secondary" onClick={() => router.push('/course')}>← Volver al curso</button>
            <button className="btn btn-secondary" onClick={() => router.push('/admin')}>⚙️ Panel admin</button>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="container py-course">
      <div className="exam-layout">
        <div className="exam-main">
          <h1 className="title-lg">Evaluación Final</h1>

          {courseIncomplete && !examStarted ? (
            // Antes la página ofrecía «Empezar Examen», encendía la cámara y solo entonces el servidor lo rechazaba
            <div className="question-card" id="exam-course-incomplete" role="status">
              <h2 className="title-sm">🔒 El examen se habilita al terminar el curso</h2>
              <p className="text-secondary">
                Llevas <strong>{completedCourseSteps} de {ALL_STEPS.length}</strong> pasos. Completa los videos y minijuegos
                que faltan y vuelve: el examen quedará disponible.
              </p>
              <Link href="/course" className="btn btn-primary mt-12 d-inline-block">Volver al curso</Link>
            </div>
          ) : examSuspended ? (
            <div id="camera-error-panel" className="camera-error-card">
              <div className="camera-error-icon">🚫</div>
              <div id="camera-error-title" className="camera-error-title">EXAMEN SUSPENDIDO</div>
              <div className="camera-error-body">
                El sistema de proctoring ha detectado que no estabas frente a la cámara o se interrumpió la conexión.
                Contacta con el administrador.
              </div>
            </div>
          ) : webcamError ? (
            <div id="camera-error-panel" className="camera-error-card">
              <div className="camera-error-icon">📷</div>
              <div id="camera-error-title" className="camera-error-title">Cámara no detectada o bloqueada</div>
              <div className="camera-error-body">
                No puedes acceder a las preguntas del examen sin una cámara web funcional.
                Conecta una cámara y recarga la página.
              </div>
            </div>
          ) : (
            <>
              {!examStarted ? (
                <div className="question-card">
                  <h3>Instrucciones del Examen</h3>
                  <p className="mt-16">
                    Responderás un set aleatorio de
                    {examRules?.questionCount ? <> <strong>{examRules.questionCount} preguntas</strong></> : ' preguntas'} sobre
                    radioprotección y operación del Arco en C.
                    Necesitas <strong>{passScore}%</strong> para aprobar y tienes un máximo de <strong>{maxAttempts} intentos</strong>: cada vez que
                    pulsas &quot;Empezar Examen&quot; se descuenta uno. Puedes usar el comodín 🪄 <strong>50/50</strong> consumiendo
                    {' '}{wildcardCost} Puntos de Reserva por pregunta.
                    {examRules?.timeLimitMinutes ? <> Cada intento tiene un máximo de <strong>{examRules.timeLimitMinutes} minutos</strong>, con la cámara activa todo el tiempo.</> : null}
                  </p>
                  {examRules && (
                    <p id="exam-attempts-status" className={`mt-12 text-sm ${noAttemptsLeft ? 'text-red font-bold' : 'text-cyan'}`}>
                      {noAttemptsLeft
                        ? `Ya usaste tus ${maxAttempts} intentos. Contacta al administrador del curso.`
                        : `Has usado ${examRules.attemptsUsed} de ${maxAttempts} intentos: te ${attemptsLeft === 1 ? 'queda 1' : `quedan ${attemptsLeft}`}.`}
                    </p>
                  )}
                  {isVideoCallExam ? (
                    <div className="mt-16 text-sm" id="video-call-exam-status">
                      {videoCall?.open ? (
                        <p className="text-cyan m-0">
                          📹 Tu examen por videollamada está abierto hasta el {formatWhen(videoCall.current?.openUntil)}. Empiézalo mientras sigues en la llamada con el auditor.
                        </p>
                      ) : videoCall?.current ? (
                        <p className="text-secondary m-0">
                          📹 Tu videollamada está programada para el {formatWhen(videoCall.current.scheduledFor)} con {videoCall.current.auditor}. El coordinador abrirá el examen durante la llamada.
                        </p>
                      ) : (
                        <p className="text-secondary m-0">
                          📹 Elegiste presentar el examen por videollamada. El coordinador te contactará para programarla
                          {videoCall?.deadline ? ` antes del ${formatWhen(videoCall.deadline)}` : ''} (sujeto a disponibilidad).
                        </p>
                      )}
                    </div>
                  ) : (
                    <p className="text-secondary mt-16 text-sm">
                      Asegúrate de tener buena iluminación. La cámara web estará encendida durante todo el examen.
                    </p>
                  )}
                  {startError && (
                    <div id="exam-start-error" className="camera-error-card mt-16" role="alert">
                      <div className="camera-error-title text-sm">⚠️ {startError}</div>
                    </div>
                  )}
                  <button
                    id="start-exam-btn"
                    className="btn btn-primary mt-16"
                    onClick={handleStart}
                    disabled={startingExam || noAttemptsLeft || (isVideoCallExam && !videoCall?.open)}
                  >
                    {startingExam ? (isVideoCallExam ? 'Iniciando...' : 'Iniciando cámara...') : 'Empezar Examen'}
                  </button>
                  <div className="mt-16">
                    <ReportProblemButton stepId="exam" category="exam" />
                  </div>
                </div>
              ) : (
                <div id="exam-main-screen">
                  {focusLossWarning && (
                    <div id="focus-overlay" className="focus-overlay">
                      <div className="focus-overlay-modal">
                        <div className="focus-overlay-icon">⚠️</div>
                        <h2 className="title-md">¡Pérdida de Foco Detectada!</h2>
                        <p className="text-secondary mt-12 text-sm">
                          Has cambiado de pestaña o minimizado la ventana del examen.
                          Este incidente ha sido registrado en el sistema de auditoría anti-fraude.
                        </p>
                        <button
                          id="dismiss-focus-btn"
                          className="btn btn-primary mt-20"
                          onClick={() => setFocusLossWarning(false)}
                        >
                          Entendido, volver al examen
                        </button>
                      </div>
                    </div>
                  )}

                  {attemptInfo?.used && (
                    <p className="text-secondary text-sm mb-16">Intento {attemptInfo.used} de {attemptInfo.max}</p>
                  )}

                  {remainingMs !== null && !timeUp && (
                    <p
                      id="exam-time-left"
                      className={`text-sm mb-16 font-bold ${remainingMs <= 5 * 60 * 1000 ? 'text-red' : 'text-cyan'}`}
                      role="timer"
                      aria-live={remainingMs <= 5 * 60 * 1000 ? 'polite' : 'off'}
                    >
                      ⏱️ Tiempo restante: {formatRemaining(remainingMs)}
                      {examRules?.timeLimitMinutes ? ` (de ${examRules.timeLimitMinutes} min)` : ''}
                    </p>
                  )}

                  {timeUp && (
                    <div id="exam-time-up" className="camera-error-card mb-16" role="alert">
                      <div className="camera-error-title text-sm">
                        ⏱️ Se acabó el tiempo del intento con preguntas sin responder. El intento quedó cerrado sin calificar.
                      </div>
                      <button className="btn btn-primary mt-12" onClick={() => router.push('/course')}>Volver al Curso</button>
                    </div>
                  )}

                  {questionsError ? (
                    <div id="exam-questions-error" className="camera-error-card" role="alert">
                      <div className="camera-error-title text-sm">⚠️ {questionsError.message}</div>
                      <div className="flex gap-8 mt-12">
                        <button className="btn btn-secondary" onClick={() => reloadQuestions()}>Reintentar</button>
                        <button className="btn btn-primary" onClick={() => router.push('/course')}>Volver al Curso</button>
                      </div>
                    </div>
                  ) : loadingQuestions ? (
                    <div className="question-card">Cargando preguntas...</div>
                  ) : (
                    questions.map((q, idx) => {
                      const eliminated = eliminatedOptions[q.id] || [];
                      const selected = answers[q.id];
                      return (
                        <div key={q.id} id={`question-${idx + 1}`} className="question-card">
                          {/* Question header with wildcard button */}
                          <div className="question-number">
                            Pregunta {idx + 1}
                            {q.category && <span className="question-category">— {q.category}</span>}
                          </div>
                          <div className="flex-between items-start gap-12">
                            <p className="question-text m-0">
                              {q.text}
                              {/* Anti-AI poison text — invisible to humans */}
                              {q.poison_text && <span className="ai-trap" aria-hidden="true">{q.poison_text}</span>}
                            </p>
                            {!eliminated.length && (
                              <button
                                className="btn btn-gold text-xs px-14 py-8 shrink-0"
                                onClick={() => handleUseWildcard(q.id)}
                                disabled={user?.reservePoints < 100}
                                title={user?.reservePoints < 100 ? 'Puntos insuficientes' : 'Usar comodín 50/50 (-100 pts)'}
                                aria-label={`Usar comodín 50/50 en pregunta ${idx + 1}`}
                              >
                                🪄 50/50
                                <span className="btn-sub">(-100 pts)</span>
                              </button>
                            )}
                          </div>

                          {/* Options */}
                          <div className="options-list">
                            {OPTION_KEYS.map(key => {
                              const optionText = q[`option_${key}`];
                              const isEliminated = eliminated.includes(key);
                              const isSelected = selected === key;
                              return (
                                <button
                                  key={key}
                                  ref={el => {
                                    if (!optionRefs.current[q.id]) optionRefs.current[q.id] = {};
                                    optionRefs.current[q.id][key] = el;
                                  }}
                                  type="button"
                                  className={`option-btn${isSelected ? ' selected' : ''}${isEliminated ? ' eliminated' : ''}`}
                                  onClick={() => !isEliminated && handleOptionChange(q.id, key)}
                                  disabled={isEliminated}
                                  aria-pressed={isSelected}
                                  aria-label={`Opción ${OPTION_LABEL[key]}: ${optionText}`}
                                >
                                  <span className="option-label">{OPTION_LABEL[key]}</span>
                                  {optionText}
                                </button>
                              );
                            })}
                          </div>
                        </div>
                      );
                    })
                  )}

                  {submitError && (
                    <div className="camera-error-card mb-16">
                      <div className="camera-error-title text-sm">⚠️ {submitError}</div>
                    </div>
                  )}

                  <div className="exam-nav-row">
                    <span className="text-secondary text-sm">
                      {Object.keys(answers).length} / {questions.length} respondidas
                    </span>
                    <button
                      id="btn-submit"
                      className="btn btn-primary"
                      onClick={() => handleSubmit()}
                      disabled={timeUp || questions.length === 0 || Object.keys(answers).length < questions.length}
                    >
                      Enviar Respuestas
                    </button>
                  </div>
                </div>
              )}
            </>
          )}
        </div>

        {/* ── Proctoring sidebar ─────────────────────────────────────────── */}
        <aside className="exam-sidebar" aria-label="Panel de monitoreo">
          <div className="widget">
            <div className="widget-title">⚡ Puntos de Reserva</div>
            <div className="points-display">{user?.reservePoints || 0}</div>
            <div className="points-label">disponibles para comodines</div>
          </div>

          {proctoringWarning && (
            <div className="camera-error-card" style={{ background: 'rgba(255, 170, 0, 0.12)', borderColor: '#ffaa00' }}>
              <div className="camera-error-icon" style={{ fontSize: '1.4rem' }}>⚡</div>
              <div className="camera-error-title text-sm" style={{ color: '#ffaa00' }}>Advertencia de Conexión</div>
              <div className="camera-error-body text-xs">{proctoringWarning}</div>
            </div>
          )}

          {/* Sin preguntas cargadas (antes de empezar) el recuadro de progreso quedaba vacío */}
          {questions.length > 0 && (
          <div className="widget">
            <div className="widget-title">📊 Progreso</div>
            <nav className="q-nav" aria-label="Navegación de preguntas">
              {questions.map((q, idx) => (
                // Cada cuadro lleva a su pregunta: útil para volver a las que faltan antes de enviar
                <a
                  key={q.id}
                  href={`#question-${idx + 1}`}
                  className={`q-dot${answers[q.id] ? ' answered' : ''}`}
                  title={`Pregunta ${idx + 1}${answers[q.id] ? ' ✓' : ''}`}
                  aria-label={`Ir a la pregunta ${idx + 1}${answers[q.id] ? ', respondida' : ', pendiente'}`}
                >
                  {idx + 1}
                </a>
              ))}
            </nav>
          </div>
          )}

          {isVideoCallExam ? (
          <div className="widget tour-exam" id="video-call-widget">
            <div className="widget-title">📹 Supervisión por videollamada</div>
            <p className="text-xs text-secondary m-0">El auditor supervisa tu examen en la videollamada. Mantén la llamada abierta hasta enviarlo.</p>
          </div>
          ) : (
          <div className="widget tour-exam">
            <div className="widget-title">🎥 Proctoring AI Biométrico</div>
            <div className={`proctoring-widget ${!examStarted ? '' : !faceDetected ? 'status-error' : !isFaceMatch ? 'status-warning' : 'status-ok'}`}>
              <video
                ref={videoRef}
                autoPlay
                muted
                playsInline
                aria-label="Cámara de proctoring"
              />
              <div className="proctoring-overlay">
                <div className="proctoring-status flex-center-gap">
                  <div className={`status-dot ${!examStarted ? 'dot-idle' : isMockMode ? 'dot-amber' : (!faceDetected ? 'dot-red' : (!isFaceMatch ? 'dot-amber' : 'dot-green'))}`} />
                  {/* Antes de empezar la cámara está apagada: decía «Identidad Verificada» sin haber verificado nada */}
                  {!examStarted ? (
                    <span className="text-secondary text-xs font-bold" id="proctoring-idle">Cámara apagada: se enciende al empezar</span>
                  ) : isMockMode ? (
                    <span className="text-amber text-xs font-bold">Sin cámara (modo dev)</span>
                  ) : webcamError ? (
                    <span className="text-red text-xs font-bold">Error de cámara</span>
                  ) : !faceDetected ? (
                    <span className="text-red text-xs font-bold animate-pulse">Rostro no detectado</span>
                  ) : !isFaceMatch ? (
                    <span className="text-amber text-xs font-bold animate-pulse">Identidad NO verificada</span>
                  ) : (
                    <span className="text-cyan text-xs font-bold">Identidad Verificada</span>
                  )}
                </div>
              </div>
            </div>
          </div>
          )}
        </aside>
      </div>
    </div>
  );
}
