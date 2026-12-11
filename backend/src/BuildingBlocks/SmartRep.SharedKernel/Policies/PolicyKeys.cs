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
/// فئات السياسات وملكيتها (القرار D2.2، BR-03): التقنية يضبطها المسؤولان، والتجارية صاحبُ القرار التجاري (المدير العام)؛
/// فلا يعدّل مسؤولٌ حدَّ اعتماد أو خصماً أو تسامحاً، ولا يعدّل المدير العام إعداداً تقنياً. لكل فئة جهة واحدة، وفئة لا جهة لها
/// لا يعدّلها أحد (ويُفشل اختبارٌ البناء إن عُرّفت سياسة بها).
/// </summary>
public static class PolicyCategories
{
    public const string Security = "security";
    public const string Tracking = "tracking";
    public const string Forecast = "forecast";

    public const string Approval = "approval";
    public const string Field = "field";
    public const string Planning = "planning";
    public const string Sales = "sales";

    /// <summary>ضوابط المخزون: تسامح فروق الاستلام ومهلة الرد (D5.4، القرار 2).</summary>
    public const string Inventory = "inventory";

    /// <summary>إعدادات تشغيل النظام (UC-30، السيناريو 3.4.1.6: «السياسات التقنية كتكرار التتبع وفترات التنبؤ»).</summary>
    public static readonly IReadOnlySet<string> Technical = new HashSet<string>(StringComparer.Ordinal) { Security, Tracking, Forecast };

    /// <summary>ضوابط العمل: حدود الاعتماد، والمصروف وتسامح الإغلاق، والخطط، والخصم والمرتجع.</summary>
    public static readonly IReadOnlySet<string> Business = new HashSet<string>(StringComparer.Ordinal) { Approval, Field, Planning, Sales, Inventory };
}

/// <summary>
/// مفاتيح السياسات المعروفة وقيمها الافتراضية. كل وحدة تقرأ سياستها بالمفتاح.
/// إضافة سياسة جديدة = سطر هنا بفئة مصنّفة في <see cref="PolicyCategories"/>، وتظهر تلقائياً بعد التشغيل في شاشة السياسات لمن يضبط فئتها.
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

    public const string ReceiptTolerancePercent = "inventory.receipt.tolerance_percent";
    public const string ReceiptToleranceMaxValue = "inventory.receipt.tolerance_max_value";
    public const string ReceiptToleranceDocumentMaxValue = "inventory.receipt.tolerance_document_max_value";
    public const string ReceiptToleranceDailyMaxValue = "inventory.receipt.tolerance_daily_max_value";
    public const string VarianceResponseHours = "inventory.variance.response_hours";

    public const string ForecastAnalysisDays = "forecast.analysis.days";
    public const string ForecastHorizonDays = "forecast.horizon.days";

    public static readonly IReadOnlyList<PolicyDefinition> Defaults =
    [
        // ----- الأمان (NFR-05) -----
        new(SessionIdleMinutes, "30", PolicyValueType.WholeNumber, PolicyCategories.Security, "مدة الخمول (بالدقائق) قبل إنهاء الجلسة تلقائياً", 5, 480),
        new(AccessTokenMinutes, "15", PolicyValueType.WholeNumber, PolicyCategories.Security, "عمر توكن الوصول بالدقائق (قصير لتقليل أثر تسربه)", 5, 60),
        new(RefreshTokenDays, "7", PolicyValueType.WholeNumber, PolicyCategories.Security, "عمر توكن التجديد بالأيام", 1, 30),
        new(MaxFailedLogins, "5", PolicyValueType.WholeNumber, PolicyCategories.Security, "عدد محاولات الدخول الفاشلة قبل قفل الحساب مؤقتاً", 3, 10),
        new(RequireApprovedDevice, "false", PolicyValueType.Boolean, PolicyCategories.Security, "اشتراط اعتماد جهاز المندوب قبل السماح له بالدخول (FR-34)"),
        new(SignInEventsRetentionMonths, "12", PolicyValueType.WholeNumber, PolicyCategories.Security, "مدة الاحتفاظ بسجل محاولات الدخول بالأشهر، يُحذف ما قبلها بمهمة ليلية؛ ونسخة كل محاولة في سجل التدقيق باقية (UC-01)", 1, 60),

        // ----- التتبع (FR-18..21، NFR-15) -----
        new(GpsIntervalSeconds, "60", PolicyValueType.WholeNumber, PolicyCategories.Tracking, "تكرار التقاط موقع المندوب بالثواني (توازن بين الدقة والبطارية)", 15, 600),
        new(VisitGeofenceMeters, "150", PolicyValueType.WholeNumber, PolicyCategories.Tracking, "نصف قطر التسامح حول موقع العميل لقبول الزيارة (BR-11)", 20, 2000),
        new(DeviationAlertMeters, "1000", PolicyValueType.WholeNumber, PolicyCategories.Tracking, "مسافة الابتعاد عن المسار المخطط التي تُطلق تنبيه انحراف", 100, 20000),
        new(LateVisitMinutes, "30", PolicyValueType.WholeNumber, PolicyCategories.Tracking, "دقائق التأخر عن موعد الزيارة المخطط قبل تنبيه المشرف", 5, 240),
        new(GpsRetentionMonths, "6", PolicyValueType.WholeNumber, PolicyCategories.Tracking, "مدة الاحتفاظ بنقاط GPS التفصيلية قبل أرشفتها (NFR-11)", 1, 36),

        // ----- الاعتماد (FR-38) -----
        new(ApprovalEscalationHours, "24", PolicyValueType.WholeNumber, PolicyCategories.Approval, "ساعات انتظار طلب الاعتماد قبل تصعيده للمستوى الأعلى", 1, 168),
        new(ApprovalLevel1MaxAmount, "500000", PolicyValueType.FractionalNumber, PolicyCategories.Approval, "أعلى مبلغ يعتمده المشرف الميداني وحده (ريال)", 0, 1_000_000_000),
        new(ApprovalLevel2MaxAmount, "2000000", PolicyValueType.FractionalNumber, PolicyCategories.Approval, "أعلى مبلغ يعتمده مدير المبيعات؛ ما فوقه للمدير المالي أو العام (ريال)", 0, 1_000_000_000),

        // ----- المصروفات والإغلاق اليومي (FR-14) -----
        new(ExpenseAutoApproveMax, "10000", PolicyValueType.FractionalNumber, PolicyCategories.Field, "أعلى مصروف ميداني يُقبل دون اعتماد (ريال)", 0, 10_000_000),
        new(ClosingCashTolerance, "1000", PolicyValueType.FractionalNumber, PolicyCategories.Field, "فرق النقدية المسموح عند الإغلاق اليومي دون اعتماد المشرف (ريال)", 0, 10_000_000),

        // ----- التخطيط (FR-06، القسم 3.6.2) -----
        new(RoutePlanRequiresApproval, "true", PolicyValueType.Boolean, PolicyCategories.Planning, "اشتراط اعتماد مدير المبيعات لخطة السير قبل نشرها للمندوب"),
        new(MaxDailyVisits, "25", PolicyValueType.WholeNumber, PolicyCategories.Planning, "الحد الأقصى لعدد الزيارات المخططة للمندوب في اليوم الواحد", 1, 80),

        // ----- المبيعات (BR-06) -----
        new(RepMaxDiscountPercent, "5", PolicyValueType.FractionalNumber, PolicyCategories.Sales, "أعلى خصم يدوي يمنحه المندوب دون اعتماد (%)", 0, 50),
        new(ReturnWindowDays, "30", PolicyValueType.WholeNumber, PolicyCategories.Sales, "مدة السماح بالمرتجع من تاريخ الفاتورة بالأيام (UC-12)", 1, 365),

        // ----- فروق استلام المخزون (F5.5: D5.4 المعدَّل، القراران 2 و3) — الحدود صفر فلا تسوية آلية حتى يرفعها المدير العام -----
        new(ReceiptTolerancePercent, "0", PolicyValueType.FractionalNumber, PolicyCategories.Inventory, "أعلى نسبة فرق لصنف في استلام التحويل تُسوّى آلياً (تلف أو فقد فقط) (%)", 0, 100),
        new(ReceiptToleranceMaxValue, "0", PolicyValueType.FractionalNumber, PolicyCategories.Inventory, "أعلى قيمة فرق لصنف تُسوّى آلياً بتكلفة الصرف (ريال)", 0, 1_000_000_000),
        new(ReceiptToleranceDocumentMaxValue, "0", PolicyValueType.FractionalNumber, PolicyCategories.Inventory, "أعلى قيمة لفروق مستند الاستلام كله تُسوّى آلياً، النقص والزيادة دون مقاصة (ريال)", 0, 1_000_000_000),
        new(ReceiptToleranceDailyMaxValue, "0", PolicyValueType.FractionalNumber, PolicyCategories.Inventory, "أعلى مجموع لما يُسوّى آلياً للمستلم الواحد في يوم العمل، لمنع تجزئة تحويل كبير (ريال)", 0, 1_000_000_000),
        new(VarianceResponseHours, "24", PolicyValueType.WholeNumber, PolicyCategories.Inventory, "مهلة رد المرسل على فرق الاستلام بالساعات؛ بعدها يُحال للاعتماد «لم يرد» ولا يُعد موافقة", 1, 168),

        // ----- التنبؤ (FR-29، BR-17) -----
        new(ForecastAnalysisDays, "60", PolicyValueType.WholeNumber, PolicyCategories.Forecast, "فترة التحليل (بالأيام): يلزم للطرف تاريخ يغطيها كاملة قبل إصدار تنبؤه، ويُحتسب الاتجاه أسبوعياً عبرها", 28, 730),
        new(ForecastHorizonDays, "30", PolicyValueType.WholeNumber, PolicyCategories.Forecast, "فترة التنبؤ المستقبلية بالأيام", 7, 180),
    ];
}
