// Supabase Edge Function: health-engine
// Canonical Daily Health & Vitals Engine v2.0 (Lean Architecture)
// Runs server-side on Deno runtime in Supabase Edge Functions.

// @ts-ignore: Resolved via deno.json or npm
import { createClient } from '@supabase/supabase-js';
import { synthesizeDailyHealthSummaryFromLean } from './engine.ts';
import type {
  LeanDailyVitalsRow,
  LeanSleepSessionRow,
  LeanIntradayHrRow,
  LeanHealthSourceRow
} from './types.ts';

const corsHeaders = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, x-client-info, apikey, content-type',
  'Access-Control-Allow-Methods': 'GET, POST, OPTIONS'
};

// @ts-ignore: Deno is defined in Supabase Edge Function runtime
Deno.serve(async (req: Request) => {
  if (req.method === 'OPTIONS') {
    return new Response('ok', { headers: corsHeaders });
  }

  try {
    // @ts-ignore: Deno is defined in runtime
    const supabaseUrl = Deno.env.get('SUPABASE_URL') || '';
    // @ts-ignore: Deno is defined in runtime
    const supabaseServiceKey = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY') || '';

    if (!supabaseUrl || !supabaseServiceKey) {
      return new Response(
        JSON.stringify({ error: 'Supabase environment variables not configured' }),
        { status: 500, headers: { ...corsHeaders, 'Content-Type': 'application/json' } }
      );
    }

    const supabase = createClient(supabaseUrl, supabaseServiceKey);

    let userId: string | null = null;
    let targetDate: string | null = null;
    let targetDates: string[] | null = null;
    let tzOffsetMin = 120;
    let preferredDevice: string | undefined = undefined;
    let processDirty = false;
    let responseMode: 'full' | 'compact' | 'watch' = 'full';

    if (req.method === 'POST') {
      const body = await req.json().catch(() => ({}));
      userId = body.user_id || body.userId || null;
      targetDate = body.date || body.local_date || null;
      if (Array.isArray(body.dates)) {
        targetDates = body.dates;
      }
      const rawTz = body.tz_offset_min ?? body.tzOffsetMin;
      if (rawTz !== undefined && rawTz !== null && rawTz !== 0) {
        tzOffsetMin = Number(rawTz) || 120;
      }
      preferredDevice = body.preferred_device || body.preferredDevice;
      processDirty = body.process_dirty === true;
      if (body.include_summary === false || body.compact === true) {
        responseMode = 'compact';
      } else if (body.include_summary === 'watch' || body.slim_watch === true) {
        responseMode = 'watch';
      }
    } else if (req.method === 'GET') {
      const url = new URL(req.url);
      userId = url.searchParams.get('user_id');
      targetDate = url.searchParams.get('date');
      const tzParam = url.searchParams.get('tz_offset_min');
      if (tzParam !== null) {
        const parsed = parseInt(tzParam, 10);
        if (!isNaN(parsed) && parsed !== 0) tzOffsetMin = parsed;
      }
      preferredDevice = url.searchParams.get('preferred_device') || undefined;
      processDirty = url.searchParams.get('process_dirty') === 'true';
      if (url.searchParams.get('include_summary') === 'false' || url.searchParams.get('compact') === 'true') {
        responseMode = 'compact';
      } else if (url.searchParams.get('include_summary') === 'watch' || url.searchParams.get('slim_watch') === 'true') {
        responseMode = 'watch';
      }
    }

    if (!userId) {
      const authHeader = req.headers.get('Authorization') || '';
      const token = authHeader.replace(/^Bearer\s+/i, '').trim();
      if (token.split('.').length === 3) {
        try {
          const payloadB64 = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
          const decoded = JSON.parse(atob(payloadB64));
          if (typeof decoded?.sub === 'string' && decoded.sub.length > 0) {
            userId = decoded.sub;
          }
        } catch (_e) {
          // Ignore malformed JWT fallback
        }
      }
    }

    // Mode A: Legacy process_dirty compatibility no-op (health_day_dirty retired in Lean v2.0)
    if (processDirty && (!userId || !targetDate) && !targetDates) {
      try {
        await supabase.rpc('apply_health_data_retention');
      } catch (e: any) {
        console.warn('Retention RPC execution notice:', e);
      }

      return new Response(JSON.stringify({ processed_count: 0, results: [] }), {
        status: 200,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    // Mode B: Process batch of explicit dates for a user
    if (userId && targetDates && targetDates.length > 0) {
      const results = [];
      for (const d of targetDates) {
        const rowRes = await processDayForUser(supabase, userId, d, tzOffsetMin, preferredDevice, responseMode);
        results.push(rowRes);
      }
      return new Response(JSON.stringify({ processed_count: results.length, results }), {
        status: 200,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    if (!userId || !targetDate) {
      return new Response(
        JSON.stringify({ error: 'Missing required parameters: user_id and date (YYYY-MM-DD)' }),
        { status: 400, headers: { ...corsHeaders, 'Content-Type': 'application/json' } }
      );
    }

    const result = await processDayForUser(
      supabase,
      userId,
      targetDate,
      tzOffsetMin,
      preferredDevice,
      responseMode
    );

    return new Response(JSON.stringify(result), {
      status: 200,
      headers: { ...corsHeaders, 'Content-Type': 'application/json' }
    });
  } catch (err: any) {
    return new Response(JSON.stringify({ error: err.message || String(err) }), {
      status: 500,
      headers: { ...corsHeaders, 'Content-Type': 'application/json' }
    });
  }
});

async function processDayForUser(
  supabase: any,
  userId: string,
  targetDate: string,
  tzOffsetMin: number,
  preferredDevice?: string,
  responseMode: 'full' | 'compact' | 'watch' = 'full'
) {
  // Compute 28-day rolling baseline window [targetDate - 28d, targetDate - 1d] & 7-day recent sleep window
  const parsedTarget = new Date(`${targetDate}T00:00:00Z`);
  const histStart = new Date(parsedTarget.getTime() - 28 * 86400 * 1000)
    .toISOString()
    .slice(0, 10);
  const sleep7dStart = new Date(parsedTarget.getTime() - 7 * 86400 * 1000)
    .toISOString()
    .slice(0, 10);

  // Fetch all 4 lean tables + 28-day rolling vitals baseline + 7-day recent sleep scalars in parallel
  const [vitalsRes, sleepRes, hrRes, historyVitalsRes, recentSleepRes, sourcesRes] = await Promise.all([
    supabase
      .from('health_daily_vitals')
      .select('*')
      .eq('user_id', userId)
      .eq('local_date', targetDate),
    supabase
      .from('health_sleep_sessions')
      .select('*')
      .eq('user_id', userId)
      .eq('local_date', targetDate)
      .order('source_priority', { ascending: true }),
    supabase
      .from('health_intraday_heart_rate')
      .select('*')
      .eq('user_id', userId)
      .eq('local_date', targetDate)
      .order('bucket_minute', { ascending: true })
      .limit(2000),
    supabase
      .from('health_daily_vitals')
      .select('local_date, source_device_key, host_device_name, resting_heart_rate, hrv_sdnn_nightly, hrv_rmssd_nightly, spo2, respiratory_rate, skin_temp_celsius')
      .eq('user_id', userId)
      .gte('local_date', histStart)
      .lt('local_date', targetDate)
      .limit(250),
    supabase
      .from('health_daily_summary')
      .select('local_date, sleep_asleep_s')
      .eq('user_id', userId)
      .gte('local_date', sleep7dStart)
      .lt('local_date', targetDate)
      .order('local_date', { ascending: false })
      .limit(7),
    supabase
      .from('health_sources')
      .select('id, user_id, display_name, device_kind, priority_sleep, priority_activity, is_custom_priority, color')
      .eq('user_id', userId)
      .order('priority_sleep', { ascending: true })
  ]);

  if (vitalsRes.error) {
    console.error(`[health-engine] health_daily_vitals query error:`, vitalsRes.error);
  }
  if (sleepRes.error) {
    console.error(`[health-engine] health_sleep_sessions query error:`, sleepRes.error);
  }
  if (hrRes.error) {
    console.error(`[health-engine] health_intraday_heart_rate query error:`, hrRes.error);
  }
  if (sourcesRes.error) {
    console.error(`[health-engine] health_sources query error:`, sourcesRes.error);
  }

  const vitalsRows = (vitalsRes.data || []) as LeanDailyVitalsRow[];
  const sleepRows = (sleepRes.data || []) as LeanSleepSessionRow[];
  const hrRows = (hrRes.data || []) as LeanIntradayHrRow[];
  const historyVitalsRows = (historyVitalsRes.data || []) as LeanDailyVitalsRow[];
  const recentSleep7dSeconds = ((recentSleepRes.data || []) as Array<{ sleep_asleep_s?: number | null }>)
    .map(r => r.sleep_asleep_s ?? 0)
    .filter(s => s > 0);
  const sourceRows = (sourcesRes.data || []) as LeanHealthSourceRow[];

  let archivedCardiovascular: any = null;
  if (hrRows.length === 0 && !preferredDevice) {
    // When granular 5-minute intraday HR buckets were pruned (>7 days retention),
    // preserve any archived All-Devices cardiovascular curve & HR zones from health_daily_summary.
    const { data: existingSummary } = await supabase
      .from('health_daily_summary')
      .select('steps, sleep_asleep_s, summary')
      .eq('user_id', userId)
      .eq('local_date', targetDate)
      .maybeSingle();

    if (vitalsRows.length === 0 && sleepRows.length === 0) {
      if (existingSummary && (existingSummary.steps !== null || existingSummary.sleep_asleep_s !== null)) {
        return { success: true, date: targetDate, preserved: true };
      }
      return { success: true, date: targetDate, empty: true };
    }

    const existingCardio = existingSummary?.summary?.cardiovascular;
    if (existingCardio && Array.isArray(existingCardio.intraday_points) && existingCardio.intraday_points.length > 0) {
      archivedCardiovascular = existingCardio;
    }
  } else if (vitalsRows.length === 0 && sleepRows.length === 0 && hrRows.length === 0) {
    return { success: true, date: targetDate, empty: true };
  }

  const summaryRow = synthesizeDailyHealthSummaryFromLean({
    userId,
    targetDate,
    vitalsRows,
    sleepRows,
    hrRows,
    historyVitalsRows,
    recentSleep7dSeconds,
    sourceRows,
    tzOffsetMin,
    preferredDevice,
    archivedCardiovascular
  });

  // Only persist canonical unfiltered summary into health_daily_summary
  if (!preferredDevice) {
    const { error: upsertErr } = await supabase
      .from('health_daily_summary')
      .upsert(
        {
          user_id: summaryRow.user_id,
          local_date: summaryRow.local_date,
          computed_at: summaryRow.computed_at,
          engine_version: summaryRow.engine_version,
          raw_watermark: summaryRow.raw_watermark,
          steps: summaryRow.steps,
          active_kcal: summaryRow.active_kcal,
          sleep_asleep_s: summaryRow.sleep_asleep_s,
          sleep_score: summaryRow.sleep_score,
          stress_avg: summaryRow.stress_avg,
          rhr: summaryRow.rhr,
          hrv_sdnn: summaryRow.hrv_sdnn,
          hrv_rmssd: summaryRow.hrv_rmssd,
          weight: summaryRow.weight,
          spo2: summaryRow.spo2,
          summary: summaryRow.summary
        },
        { onConflict: 'user_id,local_date' }
      );

    if (upsertErr) {
      throw new Error(`Failed to upsert health_daily_summary: ${upsertErr.message}`);
    }
  }

  if (responseMode === 'compact') {
    return {
      success: true,
      date: targetDate,
      synthesized_from_lean: true,
      computed_at: summaryRow.computed_at,
      engine_version: summaryRow.engine_version
    };
  }

  if (responseMode === 'watch') {
    const prim = summaryRow.summary.sleep.primary_session;
    const slimSummary = {
      ...summaryRow,
      summary: {
        date: summaryRow.summary.date,
        engine_version: summaryRow.summary.engine_version,
        computed_at: summaryRow.summary.computed_at,
        sleep: {
          primary_session: prim ? { ...prim, stages: [] } : null,
          guidance: summaryRow.summary.sleep.guidance
            ? { verdict: summaryRow.summary.sleep.guidance.verdict }
            : null
        },
        activity: {
          total_steps: summaryRow.summary.activity.total_steps,
          active_calories: summaryRow.summary.activity.active_calories,
          source_device: summaryRow.summary.activity.source_device
        },
        cardiovascular: {
          latest_bpm: summaryRow.summary.cardiovascular.latest_bpm,
          resting_bpm: summaryRow.summary.cardiovascular.resting_bpm
        },
        stress: summaryRow.summary.stress
          ? { ...summaryRow.summary.stress, intraday_points: [] }
          : null,
        readiness: summaryRow.summary.readiness ?? null
      }
    };
    return {
      success: true,
      date: targetDate,
      synthesized_from_lean: true,
      summary: slimSummary
    };
  }

  return {
    success: true,
    date: targetDate,
    synthesized_from_lean: true,
    summary: summaryRow
  };
}
