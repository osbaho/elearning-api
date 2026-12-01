import { useEffect, useRef, useState, useCallback } from 'react';
import { io } from 'socket.io-client';
import { loadFaceApi } from '../lib/faceApi';
import { frameRoute } from '../lib/proctoringFrames';

// Identidad (S-01, 2026-12-01): el navegador detecta el rostro y calcula el vector facial del cuadro
// actual; el servidor lo compara con el registrado, que ya no se envía al navegador. La respuesta
// del latido ({ match }) actualiza el aviso de identidad en pantalla.

export function useProctoring() {
  const videoRef = useRef(null);
  const [isModelLoaded, setIsModelLoaded] = useState(false);
  const [faceDetected, setFaceDetected] = useState(true);
  const [isFaceMatch, setIsFaceMatch] = useState(true); // Biometric match result
  const [webcamError, setWebcamError] = useState(false);
  const [examSuspended, setExamSuspended] = useState(false);
  const [proctoringWarning, setProctoringWarning] = useState(null); // F-3: advertencia de señal débil
  const socketRef = useRef(null);
  const heartbeatInterval = useRef(null);
  const onPlayListenerRef = useRef(null);
  // Use a ref to avoid stale closure in setInterval
  const examSuspendedRef = useRef(false);

  // Use refs for flags that must be stable across re-renders (A-09)
  const workerRef = useRef(null);
  const isWorkerReadyRef = useRef(false);
  // Momento en que se envió al worker el cuadro que aún no responde (null = libre)
  const workerBusySinceRef = useRef(null);
  // Modelos del hilo principal (respaldo sin worker): se cargan aparte de los del worker
  const mainModelsLoadedRef = useRef(false);
  const mainDetectingRef = useRef(false);
  // La sesión de supervisión en el servidor ('start_exam') se abre con el primer latido real,
  // cuando la cámara y los modelos ya funcionan, para no contar como pérdida de señal la carga inicial.
  const serverSessionRef = useRef(false);

  // Último estado enviado: confirmSupervision lo reenvía al abrir el intento
  const lastBeatRef = useRef(null);

  // payload: { faceDetected, descriptor } (vector del cuadro actual o null). La cámara simulada de
  // desarrollo envía { faceDetected, isMatch }, que solo acepta el backend de la suite E2E.
  const sendHeartbeat = useCallback((payload) => {
    const socket = socketRef.current;
    if (!socket || examSuspendedRef.current) return;
    lastBeatRef.current = payload;
    if (!serverSessionRef.current) {
      socket.emit('start_exam');
      serverSessionRef.current = true;
    }
    socket.emit('proctoring_heartbeat', payload, (res) => {
      // match null: sin vector registrado o sin rostro; solo false marca otra identidad
      if (res && payload.faceDetected) setIsFaceMatch(res.match !== false);
    });
  }, []);

  // Initialize socket connection
  useEffect(() => {
    const socketUrl = process.env.NEXT_PUBLIC_SOCKET_URL ||
      (process.env.NEXT_PUBLIC_API_URL ? process.env.NEXT_PUBLIC_API_URL.replace(/\/api\/?$/, '') : 'http://localhost:5000');

    socketRef.current = io(socketUrl, {
      withCredentials: true
    });

    // Tras una reconexión el socket es otro: reabrir la sesión de supervisión si el examen sigue en curso
    socketRef.current.on('connect', () => {
      if (serverSessionRef.current && !examSuspendedRef.current) {
        socketRef.current.emit('start_exam');
      }
    });

    socketRef.current.on('exam_suspended', (data) => {
      console.warn('Exam suspended by backend:', data.reason);
      examSuspendedRef.current = true;  // Update ref immediately
      serverSessionRef.current = false; // el servidor ya cerró la sesión
      setExamSuspended(true);
      setProctoringWarning(null); // limpiar advertencia al suspender
      if (heartbeatInterval.current) {
        clearInterval(heartbeatInterval.current);
      }
    });

    // F-3: Escuchar advertencia de señal débil antes de la suspensión
    socketRef.current.on('proctoring_warning', (data) => {
      setProctoringWarning(data.reason);
    });

    const handleTestSuspend = () => {
      examSuspendedRef.current = true;
      setExamSuspended(true);
      if (heartbeatInterval.current) clearInterval(heartbeatInterval.current);
    };

    if (process.env.NODE_ENV !== 'production') {
      window.addEventListener('__test_suspend_exam', handleTestSuspend);
    }

    return () => {
      if (socketRef.current) socketRef.current.disconnect();
      if (heartbeatInterval.current) clearInterval(heartbeatInterval.current);
      if (process.env.NODE_ENV !== 'production') {
        window.removeEventListener('__test_suspend_exam', handleTestSuspend);
      }
    };
  }, []);

  // MOCK MODE: Seguro por defecto (en producción NUNCA se activa; en desarrollo/test solo si es explícitamente habilitado)
  const [isParamMock, setIsParamMock] = useState(false);
  useEffect(() => {
    if (process.env.NODE_ENV !== 'production' && typeof window !== 'undefined') {
      const p = new URLSearchParams(window.location.search);
      if (p.get('skipCamera') === 'true') {
        // eslint-disable-next-line react-hooks/set-state-in-effect
        setIsParamMock(true);
      }
    }
  }, []);

  const DEV_MOCK_CAMERA = process.env.NODE_ENV !== 'production' && (
    process.env.NEXT_PUBLIC_ENABLE_MOCK_CAMERA === 'true' || isParamMock
  );
  const isMockMode = DEV_MOCK_CAMERA;

  // Respaldo sin worker: cargar los modelos de face-api en el hilo principal. Devuelve si quedaron
  // listos. Los del worker no sirven aquí: cada hilo tiene los suyos.
  const ensureMainThreadModels = useCallback(async () => {
    if (mainModelsLoadedRef.current) return true;
    try {
      const faceapi = await loadFaceApi();
      await faceapi.nets.tinyFaceDetector.loadFromUri('/models');
      await faceapi.nets.faceLandmark68Net.loadFromUri('/models');
      await faceapi.nets.faceRecognitionNet.loadFromUri('/models');
      mainModelsLoadedRef.current = true;
      setIsModelLoaded(true);
      return true;
    } catch (err) {
      console.error('Error loading face-api models on main thread', err);
      return false;
    }
  }, []);

  // Start webcam and detection loop
  const startProctoring = useCallback(async () => {
    // Inicializar Web Worker para inferencia biométrica en segundo plano
    if (typeof window !== 'undefined' && typeof Worker !== 'undefined' && !workerRef.current) {
      try {
        const worker = new Worker('/workers/proctoringWorker.js');
        workerRef.current = worker;

        worker.onmessage = (event) => {
          const { type, hasFace, descriptor, error } = event.data || {};
          if (type === 'INIT_SUCCESS') {
            isWorkerReadyRef.current = true;
            setIsModelLoaded(true);
          } else if (type === 'INIT_ERROR') {
            console.warn('[Proctoring Worker] Init error, will fallback to main thread:', error);
            isWorkerReadyRef.current = false;
          } else if (type === 'FRAME_PROCESSED') {
            workerBusySinceRef.current = null;
            const detected = !!hasFace;
            setFaceDetected(detected);
            if (!detected) setIsFaceMatch(false);
            sendHeartbeat({ faceDetected: detected, descriptor: detected && Array.isArray(descriptor) ? descriptor : null });
          }
        };

        worker.onerror = (err) => {
          console.warn('[Proctoring Worker] Runtime error, falling back to main thread', err);
          isWorkerReadyRef.current = false;
          workerBusySinceRef.current = null;
        };

        worker.postMessage({
          type: 'INIT',
          payload: { modelUri: '/models' }
        });
      } catch (err) {
        console.warn('[Proctoring Worker] Could not instantiate Web Worker:', err);
      }
    }

    if (DEV_MOCK_CAMERA) {
      setWebcamError(false); // Do not block exam in mock mode
      setFaceDetected(true);
      setIsFaceMatch(true);

      heartbeatInterval.current = setInterval(() => sendHeartbeat({ faceDetected: true, isMatch: true }), 3000);
      return true;
    }

    if (!videoRef.current) return false;
    const videoEl = videoRef.current;

    try {
      const stream = await navigator.mediaDevices.getUserMedia({ video: true, audio: false });
      const videoTrack = stream.getVideoTracks()[0];
      const label = videoTrack?.label?.toLowerCase() || '';
      if (label.includes('virtual') || label.includes('obs') || label.includes('snap') || label.includes('epoccam')) {
        console.warn('Virtual camera detected:', label);
        setWebcamError(true);
        stream.getTracks().forEach(t => t.stop());
        return false;
      }
      videoEl.srcObject = stream;
      setWebcamError(false);

      const onPlay = () => {
        if (heartbeatInterval.current) {
          clearInterval(heartbeatInterval.current);
        }
        heartbeatInterval.current = setInterval(async () => {
          if (!videoEl || examSuspendedRef.current) return;

          const route = frameRoute({
            workerReady: isWorkerReadyRef.current && Boolean(workerRef.current) && typeof createImageBitmap === 'function',
            workerBusySince: workerBusySinceRef.current,
            mainBusy: mainDetectingRef.current,
            now: Date.now(),
          });
          // El worker o el hilo principal siguen con el cuadro anterior: este ciclo no hace nada
          if (route === 'wait' || route === 'skip') return;

          if (route === 'reset') {
            console.warn('[Proctoring] El worker no respondió a tiempo; se continúa en el hilo principal.');
            isWorkerReadyRef.current = false;
            workerBusySinceRef.current = null;
            if (workerRef.current) {
              workerRef.current.terminate();
              workerRef.current = null;
            }
          }

          // RUTA 1: Procesamiento Tensorial en Web Worker (Offload de Hilo Principal)
          if (route === 'worker') {
            workerBusySinceRef.current = Date.now();
            try {
              const bitmap = await createImageBitmap(videoEl);
              workerRef.current.postMessage({
                type: 'PROCESS_FRAME',
                payload: { imageBitmap: bitmap }
              }, [bitmap]);
            } catch (frameErr) {
              // El próximo ciclo lo intenta de nuevo
              console.warn('[Proctoring] Error capturing bitmap for worker:', frameErr);
              workerBusySinceRef.current = null;
            }
            return;
          }

          // RUTA 2: hilo principal (sin worker, o el worker se dio por caído)
          mainDetectingRef.current = true;
          try {
            if (await ensureMainThreadModels()) {
              const faceapi = await loadFaceApi();
              const detection = await faceapi.detectSingleFace(videoEl, new faceapi.TinyFaceDetectorOptions())
                                             .withFaceLandmarks()
                                             .withFaceDescriptor();

              const hasFace = !!detection;
              setFaceDetected(hasFace);
              if (!hasFace) setIsFaceMatch(false);
              sendHeartbeat({ faceDetected: hasFace, descriptor: hasFace ? Array.from(detection.descriptor) : null });
            }
          } catch (detErr) {
            console.error('Main thread detection error:', detErr);
          } finally {
            mainDetectingRef.current = false;
          }
        }, 3000);
      };

      onPlayListenerRef.current = onPlay;
      videoEl.addEventListener('play', onPlay);
      return true;

    } catch (err) {
      // Sin cámara el examen no arranca (la página muestra el aviso) y no se consume un intento
      console.error('Webcam access denied or error', err);
      setWebcamError(true);
      setFaceDetected(false);
      setIsFaceMatch(false);
      return false;
    }
  }, [DEV_MOCK_CAMERA, ensureMainThreadModels, sendHeartbeat]); // A-09: uses refs and stable callbacks

  // Tras abrir el intento (/start-exam): reenvía el último latido para que el servidor registre la
  // supervisión desde el inicio. Los latidos anteriores no se guardan porque aún no había intento.
  const confirmSupervision = useCallback(() => {
    const last = lastBeatRef.current || (DEV_MOCK_CAMERA ? { faceDetected: true, isMatch: true } : null);
    if (last) sendHeartbeat(last);
  }, [DEV_MOCK_CAMERA, sendHeartbeat]);

  const stopProctoring = useCallback(() => {
    if (heartbeatInterval.current) {
      clearInterval(heartbeatInterval.current);
    }
    // Cerrar la sesión de supervisión: sin latidos, el servidor la daría por perdida y suspendería
    if (serverSessionRef.current && socketRef.current) {
      socketRef.current.emit('end_exam');
    }
    serverSessionRef.current = false;
    lastBeatRef.current = null;
    if (workerRef.current) {
      workerRef.current.terminate();
      workerRef.current = null;
      isWorkerReadyRef.current = false;
    }
    workerBusySinceRef.current = null;
    if (videoRef.current) {
      // Remove the stored play listener to prevent memory leaks
      if (onPlayListenerRef.current) {
        videoRef.current.removeEventListener('play', onPlayListenerRef.current);
        onPlayListenerRef.current = null;
      }
      if (videoRef.current.srcObject) {
        videoRef.current.srcObject.getTracks().forEach(t => t.stop());
        videoRef.current.srcObject = null;
      }
    }
  }, []);

  return {
    videoRef,
    isModelLoaded,
    faceDetected,
    isFaceMatch,
    examSuspended,
    proctoringWarning,
    webcamError,
    isMockMode,
    startProctoring,
    confirmSupervision,
    stopProctoring
  };
}