namespace SmartRep.SharedKernel.Policies;

/// <summary>نوع قيمة السياسة، لمنع إدخال نص في سياسة رقمية.</summary>
public enum PolicyValueType
{
    WholeNumber = 0,
    FractionalNumber = 1,
    Boolean = 2,
    Text = 3,
}

/// <summary>تعريف سياسة بقيمتها الافتراضية، يُستخدم في الزرع الأولي.</summary>
public sealed record PolicyDefinition(
    string Key,
    string DefaultValue,
    PolicyValueType ValueType,
    string Category,
    string Description,
    decimal? MinValue = null,
    decimal? MaxValue = null);

/// <summary>
/// مفاتيح السياسات المعروفة وقيمها الافتراضية. كل وحدة تقرأ سياستها بالمفتاح.
/// إضافة سياسة جديدة = سطر هنا، وتظهر تلقائياً في شاشة السياسات بعد التشغيل.
/// </summary>
public static class PolicyKeys
{
    public const string SessionIdleMinutes = "security.session.idle_minutes";
    public const string AccessTokenMinutes = "security.token.access_minutes";
    public const string RefreshTokenDays = "security.token.refresh_days";
    public const string MaxFailedLogins = "security.login.max_failed_attempts";
    public const string RequireApprovedDevice = "security.device.require_approval";
    public const string SignInEventsRetentionMonths = "security.sign_in_events.retention_months";

    public const string GpsIntervalSeconds = "tracking.gps.interval_seconds";
    public const string VisitGeofenceMeters = "tracking.visit.geofence_meters";
    public const string DeviationAlertMeters = "tracking.route.deviation_meters";
    public const string LateVisitMinutes = "tracking.visit.late_minutes";
    public const string GpsRetentionMonths = "tracking.gps.retention_months";

    public const string ApprovalEscalationHours = "approval.escalation.hours";
    public const string ApprovalLevel1MaxAmount = "approval.level1.max_amount";
    public const string ApprovalLevel2MaxAmount = "approval.level2.max_amount";

    public const string ExpenseAutoApproveMax = "field.expense.auto_approve_max";
    public const string ClosingCashTolerance = "field.closing.cash_tolerance";

    public const string RoutePlanRequiresApproval = "planning.route.require_approval";
    public const string MaxDailyVisits = "planning.route.max_daily_visits";
    public const string RepMaxDiscountPercent = "sales.discount.rep_max_percent";
    public const string ReturnWindowDays = "sales.returns.window_days";

    public const string ForecastAnalysisDays = "forecast.analysis.days";
    public const string ForecastHorizonDays = "forecast.horizon.days";

    public static readonly IReadOnlyList<PolicyDefinition> Defaults =
    [
        // ----- الأمان (NFR-05) -----
        new(SessionIdleMinutes, "30", PolicyValueType.WholeNumber, "security", "مدة الخمول (بالدقائق) قبل إنهاء الجلسة تلقائياً", 5, 480),
        new(AccessTokenMinutes, "15", PolicyValueType.WholeNumber, "security", "عمر توكن الوصول بالدقائق (قصير لتقليل أثر تسربه)", 5, 60),
        new(RefreshTokenDays, "7", PolicyValueType.WholeNumber, "security", "عمر توكن التجديد بالأيام", 1, 30),
        new(MaxFailedLogins, "5", PolicyValueType.WholeNumber, "security", "عدد محاولات الدخول الفاشلة قبل قفل الحساب مؤقتاً", 3, 10),
        new(RequireApprovedDevice, "false", PolicyValueType.Boolean, "security", "اشتراط اعتماد جهاز المندوب قبل السماح له بالدخول (FR-34)"),
        new(SignInEventsRetentionMonths, "12", PolicyValueType.WholeNumber, "security", "مدة الاحتفاظ بسجل محاولات الدخول بالأشهر، يُحذف ما قبلها بمهمة ليلية؛ ونسخة كل محاولة في سجل التدقيق باقية (UC-01)", 1, 60),

        // ----- التتبع (FR-18..21، NFR-15) -----
        new(GpsIntervalSeconds, "60", PolicyValueType.WholeNumber, "tracking", "تكرار التقاط موقع المندوب بالثواني (توازن بين الدقة والبطارية)", 15, 600),
        new(VisitGeofenceMeters, "150", PolicyValueType.WholeNumber, "tracking", "نصف قطر التسامح حول موقع العميل لقبول الزيارة (BR-11)", 20, 2000),
        new(DeviationAlertMeters, "1000", PolicyValueType.WholeNumber, "tracking", "مسافة الابتعاد عن المسار المخطط التي تُطلق تنبيه انحراف", 100, 20000),
        new(LateVisitMinutes, "30", PolicyValueType.WholeNumber, "tracking", "دقائق التأخر عن موعد الزيارة المخطط قبل تنبيه المشرف", 5, 240),
        new(GpsRetentionMonths, "6", PolicyValueType.WholeNumber, "tracking", "مدة الاحتفاظ بنقاط GPS التفصيلية قبل أرشفتها (NFR-11)", 1, 36),

        // ----- الاعتماد (FR-38) -----
        new(ApprovalEscalationHours, "24", PolicyValueType.WholeNumber, "approval", "ساعات انتظار طلب الاعتماد قبل تصعيده للمستوى الأعلى", 1, 168),
        new(ApprovalLevel1MaxAmount, "500000", PolicyValueType.FractionalNumber, "approval", "أعلى مبلغ يعتمده المشرف الميداني وحده (ريال)", 0, 1_000_000_000),
        new(ApprovalLevel2MaxAmount, "2000000", PolicyValueType.FractionalNumber, "approval", "أعلى مبلغ يعتمده مدير المبيعات؛ ما فوقه للمدير المالي أو العام (ريال)", 0, 1_000_000_000),

        // ----- المصروفات والإغلاق اليومي (FR-14) -----
        new(ExpenseAutoApproveMax, "10000", PolicyValueType.FractionalNumber, "field", "أعلى مصروف ميداني يُقبل دون اعتماد (ريال)", 0, 10_000_000),
        new(ClosingCashTolerance, "1000", PolicyValueType.FractionalNumber, "field", "فرق النقدية المسموح عند الإغلاق اليومي دون اعتماد المشرف (ريال)", 0, 10_000_000),

        // ----- التخطيط (FR-06، القسم 3.6.2) -----
        new(RoutePlanRequiresApproval, "true", PolicyValueType.Boolean, "planning", "اشتراط اعتماد مدير المبيعات لخطة السير قبل نشرها للمندوب"),
        new(MaxDailyVisits, "25", PolicyValueType.WholeNumber, "planning", "الحد الأقصى لعدد الزيارات المخططة للمندوب في اليوم الواحد", 1, 80),

        // ----- المبيعات (BR-06) -----
        new(RepMaxDiscountPercent, "5", PolicyValueType.FractionalNumber, "sales", "أعلى خصم يدوي يمنحه المندوب دون اعتماد (%)", 0, 50),
        new(ReturnWindowDays, "30", PolicyValueType.WholeNumber, "sales", "مدة السماح بالمرتجع من تاريخ الفاتورة بالأيام (UC-12)", 1, 365),

        // ----- التنبؤ (FR-29، BR-17) -----
        new(ForecastAnalysisDays, "60", PolicyValueType.WholeNumber, "forecast", "فترة التحليل (بالأيام): يلزم للطرف تاريخ يغطيها كاملة قبل إصدار تنبؤه، ويُحتسب الاتجاه أسبوعياً عبرها", 28, 730),
        new(ForecastHorizonDays, "30", PolicyValueType.WholeNumber, "forecast", "فترة التنبؤ المستقبلية بالأيام", 7, 180),
    ];
}
