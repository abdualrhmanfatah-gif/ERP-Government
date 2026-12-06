# التحقق ومعايير قبول التطبيق

هذه مصفوفة **للتنفيذ المستقبلي**. لم تُشغّل اختبارات التطبيق ضمن مهمة إعداد الخطة. اختبارات DB/concurrency/outbox والوظيفية والقبول تحتاج SQL Server/Aspire/Docker كما يحدد المستودع.

## 1. مصفوفة القبول

| ID | السيناريو | الإثبات المطلوب | مستوى الفحص |
|---|---|---|---|
| V01 | إنشاء بطاقة فقط | Draft، لا قيمة مالية أو قيد، DepartmentId مستقل، لا حقول اقتناء في أمر البطاقة | Unit + Functional |
| V02 | شراء جديد | مصدر Operational واحد، قيد Draft ثم Approved/Posted، RecognizedCost يطابق لقطة الأسطر، ثم Registered | Functional |
| V03 | هبة/تحويل وارد/إنشاء ذاتي | قيمة قياس موثقة وحساب مقابل صريح؛ لا اشتراط شراء وهمي ولا حساب مفترض من النوع وحده | Unit + Functional |
| V04 | تفعيل الأصل | يفشل قبل مصدر معتمد؛ ينجح بعده بالتاريخ الصحيح ولا ينشئ قيدًا ثانيًا | Functional + UI |
| V05 | تعديل مصدر مرحّل | يرفض تعديل مبلغ/عملة/نمط المصدر من البطاقة أو تفاصيل المصدر، ويشير لمسار التصحيح | Unit + Functional |
| V06 | ربط قيد مشتريات سابق | Posted ومبالغ/حسابات صحيحة، تخصيص محفوظ، لا قيد إضافي، لا تعديل سطر مرحّل | Functional |
| V07 | افتتاح يدوي | حفظ رأس وتفاصيل وأصول Draft دون دورات/سطور إهلاك؛ القيم المعتمدة بعد ترحيل/ربط القيد فقط | Functional |
| V08 | افتتاح مع مجمع انخفاض | حسابات gross/depreciation/impairment/net صحيحة، توازن أساسي، لا مصروف إهلاك | Functional |
| V09 | سباق مصدرين على أصل | Recognition وOpening متزامنان؛ ينجح مسار واحد ولا يترك الآخر مصدرًا/قيدًا يتيمًا | SQL Integration |
| V10 | تسليم الحدث مرتين | قيد واحد ونفس هوية المصدر/المحاولة، إكمال واحد دون تكرار تخصيص | Integration Outbox |
| V11 | تعطل قبل/بعد إنشاء القيد | إعادة التشغيل لا تنشئ قيدًا ثانيًا، ولا تعتمد المصدر قبل اكتمال المحاسبة | Integration Outbox |
| V12 | القيد مرحّل والإكمال متأخر | تظهر Pending، تمنع حركة لاحقة/تفعيل، يسترد المصدر من الحدث/اللقطة دون إعادة ترحيل | Integration + Functional |
| V13 | إلغاء قبل الترحيل وإعادة الطلب | القيد الملغى باقٍ، المصدر Draft، محاولة جديدة صريحة، والقديم لا يعود بسبب حدث متأخر | Functional + Integration |
| V14 | الافتتاح مرة واحدة | مثال 100000/40000 ثم إهلاك 2000 يعطي مجمع 42000 وصافي 58000؛ لا جمع لقطات كل سطر | Unit + Functional |
| V15 | asOfDate | قبل القطع غير مثبت؛ عند القطع رصيده الافتتاحي؛ بعده الحركات المؤهلة حتى التاريخ فقط | Unit |
| V16 | أصل مهلك بالكامل | gross=100000 وdepreciation=100000 وnet=0 يبقى Active، والقيد ذو مدين/دائن 100000 صالح | Functional + UI |
| V17 | حدود الدفعة | سالبة/صافي سالب/هوية مكررة ترفض؛ كل gross=0 لا ينتج قيدًا؛ عدة دفعات بالفترة دون تكرار أصل؛ تاريخ قطع ليس أول يوم من السنة المالية يرفض (FR-034) | Unit + Functional |
| V18 | أنواع الحالات | Registered لا يهلك قبل جاهزيته؛ UnderMaintenance لا يوقف الإهلاك تلقائيًا؛ الاستبعاد من مستند مرحّل فقط | Unit + Functional |
| V19 | إدارة غير إدارة الموظف | اختلافهما مقبول وتعديل الموظف الإداري لا يغير بطاقة الأصل أو لقطاتها | Functional + UI |
| V20 | نقل إدارة فقط/تفريغ الحيازة | تغيير مطلوب فقط، حفظ قيم From/To الثلاث، فحص نسختين، retry بلا أثر ثانٍ | Unit + SQL Integration |
| V21 | جرد بإدارة وأصل بلا موظف | يشمله نطاق الإدارة؛ لقطة النظام لا تتغير بعد نقل الأصل أو الموظف | Functional |
| V22 | تحسين رأسمالي | يظهر في القيمة بعد ترحيله فقط، إهلاكه من جاهزية مكوّنه، لا تكرار إهلاك/مجمع المكوّن الأساسي | Unit + Functional |
| V23 | تغيير المجموعة/العمر | لا تغيير لمبلغ/عرض سطر مرحّل أو لقطة سابقة؛ معاينة لاحقة تستخدم السياسة النافذة | Unit + Functional |
| V24 | قيد أجنبي وسعر تغير | العملة والمبلغ الأساسي من تحويل DocumentDate المثبت؛ لا قبول معاينة/موافقة غير مطابقة؛ لا إعادة احتساب بتاريخ اليوم | Accounting Unit + Functional |
| V25 | توزيع سطر على عدة أصول | مجموع الحجوزات/التخصيصات ضمن المبلغ؛ طلبان متزامنان لا يتجاوزانه؛ مبالغ الأطراف تتوازن | SQL Integration |
| V26 | قيد أجنبي قديم بلا دليل | رفض واضح بدلاً من تخمين سعر؛ القيد الأساسي الموثق قابل للربط | Functional |
| V27 | بوابات الحساب والفترة | حساب غير قابل للترحيل/سعر ناقص/سنة مغلقة/فترة أقفلت بعد الاعتماد تمنع Posted بلا أثر جزئي | Functional |
| V28 | نسخة اعتماد/ترحيل قديمة | Conflict حقيقي؛ لا موافقتان على قيم مختلفة أو تجاوز RowVersion | Accounting Integration |
| V29 | عكس انخفاض/تقييم/تحسين | أصل موجب وعكس مستقل بالتاريخ الصحيح، دون رفع قيمة التاريخ السابق أو تغيير الحالة قبل المحاسبة | Unit + Functional |
| V30 | عكس مصدر أولي | اعتماديات لاحقة تمنعه من واجهتي المحاسبة والأصول؛ بعد تسويتها يسمح بعكس متوازن مع الحفاظ على عرض التاريخ السابق؛ وبعد اكتماله يعود الأصل إلى `Draft` بلا مصدر ويُتاح تسجيل مصدر جديد (FR-028) | Functional |
| V31 | ملف ومعاينة قديمة | الملف لا يحفظ، خطأ صف يمنع الكل، تغيير مدخل/مرجع يبطل المعاينة؛ قالب عربي وCSV يعطيان نفس نتيجة اليدوي | Unit + Functional + UI |
| V32 | استبعاد بعد تحسين/تقييم/انخفاض | قيد متوازن ومطابق لكل المكونات والمتحصلات والتكاليف؛ القيمة المحتفظ بها صفر بعد نفاذه مع صحة التاريخ السابق | Functional |
| V33 | مصدر نقل تغيّر أثناء المسودة | تغيير إدارة/موظف/موقع الأصل يرفض التنفيذ القديم، ولا يعيد كتابة تاريخ الجرد/النقل | SQL Integration |
| V34 | الصلاحيات | رفض مباشر من API/use case لكل فعل غير مخول؛ import لا يمنح JournalEntries.Post؛ لا كشف قيد عبر ID غير مصرح | Functional + UI |
| V35 | تجربة المستخدم | العربية وRTL والفاتح/الداكن ولوحة المفاتيح، أخطاء حقول وصفوف وحالة انتظار، زر التفعيل يستدعي activate الصحيح | Playwright |
| V36 | قراءة مجمعة وعميل مطابق | عدد استعلامات ثابت لصفحة أصول، لا N+1، client مولد، typecheck/lint/build، لا Assert.Pass في القبول المتأثر | Integration + Static + UI |
| V37 | الزمن التشغيلي | احتساب/تأكيد إهلاك شهري وقراءة قيمة أصل بتاريخ سابق خلال أقل من 5 دقائق على البيانات المرجعية (SC-005) | Functional + UI (قياس زمني) |

## 2. بيانات مرجعية مستقلة عن التطبيق

### افتتاح مع انخفاض وإهلاك لاحق

```text
Opening gross                 100000
Opening depreciation           40000
Opening impairment             10000
Opening net                    50000
Subsequent posted depreciation  2000
Expected depreciation          42000
Expected net                   48000
```

القيد الافتتاحي المتوقع: مدين حساب الأصل 100000، دائن مجمع الإهلاك 40000، دائن مجمع الانخفاض 10000، دائن مقابل الافتتاح 50000. لا سطر مصروف إهلاك في الافتتاح، ولا خسارة انخفاض جديدة عن تاريخ القطع.

### أصل تشغيلي وحركات لاحقة

```text
Recognized cost               1000000
Posted capital improvement     200000
Total posted depreciation      300000
Net impairment                  50000
Expected carrying amount       850000
```

نسخة asOf قبل التحسين تستبعد 200000. نسخة قبل الانخفاض تستبعد أثره. العكس النافذ في تاريخ لاحق لا يغير قيمة تاريخ أقدم. تُضاف حالة إعادة تقييم منفصلة بأثر موقّع ثم استبعاد كامل لاختبار مطابقة القيد.

### التخصيص والتزامن

سطر أصل أساسي 100000: حجز الأصل أ=60000 والأصل ب=40000 صالح. طلب ثالث بمبلغ موجب يرفض. في طلبين متزامنين كل منهما 60000 على سطر خالٍ، ينجح واحد فقط ولا تنتهي الحجوزات عند 120000. اختبار آخر يثبت أن سطر المقابل يمكن توزيعه بأجزاء متوازنة دون قيد/نسخ مصطنعة.

## 3. الملفات الاختبارية المستهدفة

**قائمة موجودة للتوسيع:**

- `tests/Application.UnitTests/Assets/AssetValuationServiceTests.cs`.
- `tests/Application.UnitTests/Assets/Depreciation/AssetDepreciationRunTests.cs`.
- `tests/Application.UnitTests/Assets/AssetTransactions/AssetPostingWiringTests.cs`.
- `tests/Application.UnitTests/Assets/Assets/Commands/` و`Queries/`.
- `tests/Application.UnitTests/Assets/AssetTransfers/TransferExecutionTests.cs` و`TransferDepartmentSnapshotTests.cs` و`TransferValidationTests.cs`.
- `tests/Application.UnitTests/Assets/PhysicalCounts/PhysicalCountFlowTests.cs`.
- `tests/Application.UnitTests/Accounting/JournalEntries/`، خصوصًا Post/RateResolution/Reverse/Concurrency ذات الصلة.
- `tests/Infrastructure.IntegrationTests/OutboxRecoveryTests.cs`.
- `tests/Application.FunctionalTests/Accounting/JournalEntryLifecycleTests.cs` و`JournalEntryConcurrencyTests.cs`.
- `tests/Web.AcceptanceTests/Features/AssetLifecycle.feature` وStepDefinitions وPages المقابلة.

**تغطية جديدة مطلوبة:** Domain لقواعد المصدر/الحالة والمكوّن، Infrastructure لفهارس الحيازة/المصدر/التخصيص، وFunctional تحت Assets/{Recognition,OpeningBalances,CapitalImprovements,FinancialLifecycle}، وصفحات/خطوات قبول للإثبات والافتتاح. أسماء المجلدات الجديدة مقترحة؛ لا تُذكر باعتبارها اختبارات موجودة.

لا تكفي Moq لإثبات قفل الصف/Serializable أو filtered unique index أو outbox بعد انقطاع العملية. ولا يكفي عدد اختبارات ناجح إذا كان filter لم يجد الاختبارات المقصودة.

## 4. أوامر التحقق عند التنفيذ

من جذر المستودع، بالترتيب المناسب بعد تحديث المخطط المحلي:

```powershell
dotnet build
dotnet test tests/Domain.UnitTests
dotnet test tests/Application.UnitTests
dotnet test tests/Infrastructure.IntegrationTests --filter 'FullyQualifiedName~OutboxRecoveryTests|FullyQualifiedName~Assets'
dotnet test tests/Application.FunctionalTests --filter 'FullyQualifiedName~Assets|FullyQualifiedName~JournalEntryLifecycleTests|FullyQualifiedName~JournalEntryConcurrencyTests'
dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true
```

اختيار filter اختبارات Infrastructure الجديدة يطابق أسماءها الفعلية وقت إنشائها؛ يُتحقق من عدد الحالات المنفذة. اختبار recovery أوسع يُشغّل إذا تغيّر عقد أحداث المحاسبة لمصادر أخرى.

من `src/Web/ClientApp`:

```powershell
npm run generate-api
npm run lint
npx tsc -b --pretty false
npm run build
npm run design:check
```

يتحقق المنفذ من tsconfig الفعلي ويستخدم أمر typecheck المعرّف في المشروع إن أُضيف بدل تكراره. Vite build وحده لا يغني عن فحص الأنواع. لا حاجة لإعادة توليد tokens إلا إذا تغيّر المصدر اليدوي.

تشغيل مشروع قبول الويب أو الفلتر الحقيقي للرحلات المعدّلة بعد التأكد من توفر Docker/Playwright:

```powershell
dotnet test tests/Web.AcceptanceTests
```

أمر `scripts/reset-ef-database.ps1` **ليس اختبارًا** ولا يُشغّل تلقائيًا ضمن هذه القائمة. يُستخدم في مرحلة تسليم مخطط التطوير فقط بعد تحقق الهدف المحلي والسياسة المعتمدة. يعاد توليد العميل بعد المخطط/API النهائي؛ لا تعديل يدوي للملفات المولدة.

## 5. قائمة تسليم التنفيذ

- [ ] كل المهام المطلوبة مكتملة، مع عدم إسقاط التحسين أو ربط القيود أو الاسترداد أو الإدارة المستقلة من التسليم.
- [ ] أصل واحد/مصدر أولي نافذ واحد، وتنافس SQL مثبت باختبار.
- [ ] الترحيل والمعالجة الدائمة والتخصيص مرة واحدة لكل محاولة؛ فشل لا يترك Posted ناقصًا دون مسار استرداد مرئي.
- [ ] قيمة المصدر والقيود والتقييم متطابقة، والعملات/التواريخ/العكس مثبتة.
- [ ] لا افتتاح في دورات الإهلاك، ولا قيمة مالية مستقلة على Assets.
- [ ] لا تعديل مباشر لحالة Disposed أو الحيازة المعتمدة من بطاقة الأصل.
- [ ] الإدارة الحالية من بطاقة الأصل، ولقطات النقل والجرد مستقرة.
- [ ] لا كتابة مباشرة لـ Posted/JournalEntryLines من مسارات الأصول المتأثرة خارج أوامر المحاسبة.
- [ ] لا `Assert.Pass()` بديلًا عن إثبات السلوك في خطوات القبول المتأثرة.
- [ ] اختبارات المال Functional حقيقية وبناء نظيف بلا إسكات warnings.
- [ ] API/client/الواجهة/schema/docs متسقة، وتجارب العربية وRTL والوضعين مجرّبة.
- [ ] ملفات المستخدم السابقة محفوظة، ولا commit/push/reset أو تغييرات غير مرتبطة.

عند تعذر بيئة اختبار، يُسجل اسم الفحص والسبب وما تم التحقق منه، وتبقى بوابته غير مكتملة. اكتمال الخطة المكتوبة لا يُقدَّم على أنه اجتياز لهذه القائمة.
