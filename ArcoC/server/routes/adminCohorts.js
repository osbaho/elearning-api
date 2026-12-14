import express from 'express';
import { get, all, withTransaction } from '../config/db.js';
import { authenticateToken, requireAdmin } from '../middleware/auth.js';
import { EXAM_PASS_SCORE_PERCENT } from '../config/examRules.js';
import { logAdminAction } from '../services/adminActions.js';
import { formulaTextError } from '../utils/csv.js';
import { cleanTextValue as cleanText, optionalDateValue as optionalDate } from '../validation/schemas.js';
import { getSealedCohorts, cohortDto, validateCohortDates } from '../services/cohorts.js';
import { idParam } from '../utils/ids.js';
import { isUniqueViolation } from '../utils/dbErrors.js';
import { realStudentsOnly } from '../services/testStudents.js';

/**
 * Promociones del administrador: listado con métricas, creación y edición (fechas de acceso y
 * nombre). Cerrar y sellar una promoción está en admin.js. Toda modificación queda en
 * admin_actions. Antes vivía en adminManagement.js (PLAN_DE_MEJORAS.md A3).
 */
const router = express.Router();
router.use('/cohorts', authenticateToken, requireAdmin);

// GET /api/admin/cohorts — promociones con fechas, estado de acceso, métricas y sello
router.get('/cohorts', async (req, res) => {
  try {
    // Coordinador: solo sus promociones
    const scope = req.staffScope;
    const scopeIds = scope && !scope.all ? scope.cohortIds : null;
    const scopeWhere = scopeIds ? (scopeIds.length ? `WHERE c.id IN (${scopeIds.map(() => '?').join(', ')})` : 'WHERE 1 = 0') : '';
    const scopeParams = scopeIds || [];
    // CAST(... AS NUMERIC): en PostgreSQL ROUND(x, 2) solo existe para NUMERIC. Todas las
    // columnas no agregadas van en el GROUP BY (PostgreSQL lo exige).
    const rows = await all(`
      SELECT c.id, c.name, c.starts_on, c.ends_on, c.description,
             COUNT(s.id) AS total_students,
             SUM(CASE WHEN s.exam_score >= ? THEN 1 ELSE 0 END) AS certified_students,
             SUM(CASE WHEN s.id IS NOT NULL AND (s.exam_score IS NULL OR s.exam_score < ?) THEN 1 ELSE 0 END) AS in_progress_students,
             SUM(CASE WHEN s.id IS NOT NULL AND COALESCE(s.is_active, 1) = 0 THEN 1 ELSE 0 END) AS inactive_students,
             SUM(CASE WHEN s.id IS NOT NULL AND s.password_set_at IS NULL THEN 1 ELSE 0 END) AS pending_activation,
             ROUND(CAST(AVG(s.exam_score) AS NUMERIC), 2) AS avg_score,
             COALESCE(SUM(COALESCE(s.proctoring_incidents, 0) + COALESCE(s.focus_violations, 0)), 0) AS total_incidents,
             cc.closed_at, cc.cohort_seal_hash
        FROM cohorts c
        LEFT JOIN students s ON s.cohort = c.name AND s.role = 'student' AND ${realStudentsOnly('s')}
        LEFT JOIN cohort_closures cc ON cc.cohort_name = c.name
       ${scopeWhere}
       GROUP BY c.id, c.name, c.starts_on, c.ends_on, c.description, cc.closed_at, cc.cohort_seal_hash
       ORDER BY c.name ASC
    `, [EXAM_PASS_SCORE_PERCENT, EXAM_PASS_SCORE_PERCENT, ...scopeParams]);

    res.json({
      success: true,
      cohorts: rows.map((r) => cohortDto(r, {
        total_students: r.total_students || 0,
        certified_students: r.certified_students || 0,
        in_progress_students: r.in_progress_students || 0,
        inactive_students: r.inactive_students || 0,
        pending_activation: r.pending_activation || 0,
        avg_score: r.avg_score ?? null,
        total_incidents: r.total_incidents || 0,
        closed_at: r.closed_at || null,
        cohort_seal_hash: r.cohort_seal_hash || null,
        isClosed: !!r.closed_at,
        sealHash: r.cohort_seal_hash || null,
        closedAt: r.closed_at || null,
      })),
    });
  } catch (err) {
    console.error('Error fetching cohorts:', err);
    res.status(500).json({ error: 'Error al consultar promociones.' });
  }
});


// POST /api/admin/cohorts — { name, startsOn?, endsOn?, description? }
router.post('/cohorts', async (req, res) => {
  try {
    const name = cleanText(req.body?.name, 80);
    if (name.length < 2) return res.status(400).json({ error: 'El nombre de la promoción es requerido (mínimo 2 caracteres).' });
    const nameError = formulaTextError(name, 'El nombre de la promoción');
    if (nameError) return res.status(400).json({ error: nameError });
    const startsOn = optionalDate(req.body?.startsOn);
    const endsOn = optionalDate(req.body?.endsOn);
    const datesError = validateCohortDates(startsOn, endsOn);
    if (datesError) return res.status(400).json({ error: datesError });
    const description = cleanText(req.body?.description, 500) || null;

    if (await get('SELECT id FROM cohorts WHERE LOWER(name) = LOWER(?)', [name])) {
      return res.status(409).json({ error: `Ya existe la promoción "${name}".` });
    }

    const cohort = await withTransaction(async (tx) => {
      await tx.run(
        'INSERT INTO cohorts (name, starts_on, ends_on, description, created_by_admin_id) VALUES (?, ?, ?, ?, ?)',
        [name, startsOn, endsOn, description, req.user.id]
      );
      const row = await tx.get('SELECT * FROM cohorts WHERE name = ?', [name]);
      await logAdminAction({
        adminId: req.user.id, action: 'cohort.create', targetType: 'cohort', targetId: row.id,
        details: { name, startsOn, endsOn },
      }, tx);
      return row;
    });
    res.status(201).json({ success: true, cohort: cohortDto(cohort) });
  } catch (err) {
    // Creación simultánea del mismo nombre: la que llega segunda es un duplicado, no un fallo
    if (isUniqueViolation(err)) {
      return res.status(409).json({ error: `Ya existe la promoción "${req.body?.name}".` });
    }
    console.error('Error creating cohort:', err);
    res.status(500).json({ error: 'Error al crear la promoción.' });
  }
});

// PATCH /api/admin/cohorts/:id — { name?, startsOn?, endsOn?, description? } (null borra una fecha)
router.patch('/cohorts/:id', async (req, res) => {
  try {
    const cohortId = idParam(req.params.id);
    const cohort = Number.isInteger(cohortId) ? await get('SELECT * FROM cohorts WHERE id = ?', [cohortId]) : null;
    if (!cohort) return res.status(404).json({ error: 'Promoción no encontrada.' });
    if ((await getSealedCohorts()).has(cohort.name)) {
      return res.status(409).json({ error: `La promoción "${cohort.name}" está cerrada y sellada: ya no se puede modificar.` });
    }

    const body = req.body || {};
    const next = {
      name: body.name !== undefined ? cleanText(body.name, 80) : cohort.name,
      starts_on: body.startsOn !== undefined ? optionalDate(body.startsOn) : cohort.starts_on,
      ends_on: body.endsOn !== undefined ? optionalDate(body.endsOn) : cohort.ends_on,
      description: body.description !== undefined ? (cleanText(body.description, 500) || null) : cohort.description,
    };
    if (next.name.length < 2) return res.status(400).json({ error: 'El nombre de la promoción es requerido (mínimo 2 caracteres).' });
    if (body.name !== undefined) {
      const nameError = formulaTextError(next.name, 'El nombre de la promoción');
      if (nameError) return res.status(400).json({ error: nameError });
    }
    const datesError = validateCohortDates(next.starts_on, next.ends_on);
    if (datesError) return res.status(400).json({ error: datesError });

    const changed = Object.keys(next).filter((k) => (next[k] ?? null) !== (cohort[k] ?? null));
    if (changed.length === 0) return res.json({ success: true, cohort: cohortDto(cohort), unchanged: true });

    if (next.name !== cohort.name && await get('SELECT id FROM cohorts WHERE LOWER(name) = LOWER(?) AND id != ?', [next.name, cohortId])) {
      return res.status(409).json({ error: `Ya existe la promoción "${next.name}".` });
    }

    const updated = await withTransaction(async (tx) => {
      await tx.run(
        'UPDATE cohorts SET name = ?, starts_on = ?, ends_on = ?, description = ? WHERE id = ?',
        [next.name, next.starts_on, next.ends_on, next.description, cohortId]
      );
      // students.cohort guarda el nombre: renombrar mueve a sus estudiantes con ella
      if (next.name !== cohort.name) {
        await tx.run('UPDATE students SET cohort = ? WHERE cohort = ?', [next.name, cohort.name]);
      }
      await logAdminAction({
        adminId: req.user.id, action: 'cohort.update', targetType: 'cohort', targetId: cohortId,
        reason: cleanText(body.reason, 500) || null,
        details: {
          before: Object.fromEntries(changed.map((k) => [k, cohort[k] ?? null])),
          after: Object.fromEntries(changed.map((k) => [k, next[k] ?? null])),
        },
      }, tx);
      return tx.get('SELECT * FROM cohorts WHERE id = ?', [cohortId]);
    });
    res.json({ success: true, cohort: cohortDto(updated) });
  } catch (err) {
    console.error('Error updating cohort:', err);
    res.status(500).json({ error: 'Error al actualizar la promoción.' });
  }
});

export default router;
