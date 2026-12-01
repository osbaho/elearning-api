'use client';

import { useEffect, useId, useRef } from 'react';

const FOCUSABLE = [
  'a[href]', 'area[href]', 'button:not([disabled])', 'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])', 'textarea:not([disabled])', 'iframe', '[tabindex]:not([tabindex="-1"])',
  '[contenteditable="true"]',
].join(',');

function focusableIn(node) {
  return [...node.querySelectorAll(FOCUSABLE)].filter((el) => el.offsetParent !== null || el === document.activeElement);
}

/**
 * Caja de un modal accesible (va dentro de .modal-backdrop):
 * - se anuncia como diálogo modal y toma su nombre del primer título (h2/h3) o de ariaLabel;
 * - al abrir, el foco entra al modal; Tab y Shift+Tab no salen de él;
 * - Escape lo cierra (si hay onClose) y, al cerrar, el foco vuelve a donde estaba.
 */
export default function ModalDialog({ onClose, className = 'modal-dialog', ariaLabel, children, ...rest }) {
  const ref = useRef(null);
  const fallbackId = useId();
  const onCloseRef = useRef(onClose);

  useEffect(() => {
    onCloseRef.current = onClose;
  }, [onClose]);

  useEffect(() => {
    const node = ref.current;
    if (!node) return undefined;
    const previouslyFocused = document.activeElement;

    // Nombre accesible: el título visible del modal, salvo que se pase ariaLabel
    if (!ariaLabel && !node.hasAttribute('aria-labelledby')) {
      const heading = node.querySelector('h1, h2, h3, h4');
      if (heading) {
        if (!heading.id) heading.id = `modal-title-${fallbackId.replace(/:/g, '')}`;
        node.setAttribute('aria-labelledby', heading.id);
      }
    }

    // Foco inicial: el primer campo del cuerpo si lo hay; si no, la caja misma
    const firstField = node.querySelector('.modal-body input:not([disabled]), .modal-body select:not([disabled]), .modal-body textarea:not([disabled])');
    (firstField || node).focus({ preventScroll: true });

    const onKeyDown = (event) => {
      if (event.key === 'Escape' && onCloseRef.current) {
        event.stopPropagation();
        onCloseRef.current();
        return;
      }
      if (event.key !== 'Tab') return;
      const items = focusableIn(node);
      if (items.length === 0) {
        event.preventDefault();
        node.focus();
        return;
      }
      const first = items[0];
      const last = items[items.length - 1];
      if (event.shiftKey && (document.activeElement === first || document.activeElement === node)) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    };
    node.addEventListener('keydown', onKeyDown);

    return () => {
      node.removeEventListener('keydown', onKeyDown);
      if (previouslyFocused && typeof previouslyFocused.focus === 'function' && document.contains(previouslyFocused)) {
        previouslyFocused.focus({ preventScroll: true });
      }
    };
  }, [ariaLabel, fallbackId]);

  return (
    <div
      {...rest}
      ref={ref}
      className={className}
      role="dialog"
      aria-modal="true"
      aria-label={ariaLabel}
      tabIndex={-1}
      onClick={(e) => e.stopPropagation()}
    >
      {children}
    </div>
  );
}
