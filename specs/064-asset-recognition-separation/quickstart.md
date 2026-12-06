# Quickstart: فصل بطاقة الأصل عن الإثبات والأرصدة الافتتاحية (064)

دليل تشغيل وتحقق من الصيغة النهائية. لا يحتوي كود تنفيذ؛ التفاصيل في [data-model.md](data-model.md) و[contracts/api.md](contracts/api.md)، ومعايير القبول الكاملة في [verification.md](verification.md).

## Prerequisites

- Docker يعمل (Aspire يشغّل SQL Server في حاوية).
- SDK .NET 10 وحزم الواجهة مثبتة (`npm install` في `src/Web/ClientApp` عند الحاجة).
- قاعدة تطوير محلية قابلة للإتلاف فقط (DEP-032)؛ لا تنفيذ reset على هدف مجهول أو مشترك.

## Run

```powershell
dotnet run --project src\AppHost    # SQL Server container + Web API + frontend (Vite)
```

## Verify (بوابة التحقق)

```powershell
dotnet build
dotnet test tests\Application.UnitTests
dotnet test tests\Application.FunctionalTests     # Docker مطلوب
dotnet test tests\Web.AcceptanceTests             # Playwright + رحلة الواجهة

# بعد أي تغيير في نقاط النهاية (سلسلة توليد متتالية، من src\Web\ClientApp):
dotnet build src\Web\Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true
npm run generate-api
npm run lint
npm run design:check
```

## Scenario 1 — الإثبات التشغيلي والتفعيل (V01–V05، SC-007)

1. أنشئ بطاقة أصل بلا حقول مالية، بإدارة مستقلة عن الموظف.
2. سجّل إثبات شراء (عملة، طرف، حساب مقابل صريح) → معاينة → حفظ → اعتماد → إنشاء قيد → إرسال/اعتماد/ترحيل من شاشات المحاسبة.
3. **المتوقع**: مصدر أولي واحد معتمد، `recognizedCost` من لقطة الترحيل لا من المعاينة، الأصل `Registered`، ثم تفعيل بتاريخ الجاهزية → `Active`؛ والتفعيل قبل اكتمال المصدر مرفوض.
4. كرر «إنشاء القيد» أو أعد تسليم الحدث → لا قيد ثانٍ بنفس هوية المصدر/المحاولة (V10–V13).

## Scenario 2 — دفعة افتتاح يدوية (V07–V08، V14–V17، SC-005)

1. أنشئ دفعة بـ `openingDate` = أول يوم من السنة المالية، وأصلًا بـ `gross=100000 / depreciation=40000 / impairment=10000`.
2. معاينة → إجماليات و`validRows` و`inputHash`؛ ثم حفظ → اعتماد → إنشاء قيد → ترحيل.
3. **المتوقع**: قيد متوازن (مدين أصل 100000 / دائن مجمع إهلاك 40000 / دائن مجمع انخفاض 10000 / دائن مقابل افتتاح 50000)، والأصل `Active` أو `Registered` حسب `historicalInService`، ولا مصروف إهلاك افتتاحي.
4. `openingDate` ليس أول يوم من السنة → رفض برمز `Assets.InvalidOpeningDate`.
5. أصل مهلك بالكامل (net=0) يُقبل ويُفعّل، ولا يُعد قيدًا صفريًا.

## Scenario 3 — استيراد ملف (V31، FR-033)

1. نزّل القالب من `/api/AssetOpeningBalances/template`؛ ارفع ملفًا صحيحًا ضمن 1000 صف/5MB → معاينة بنفس نتيجة الإدخال اليدوي.
2. ملف بخطأ صف واحد → لا حفظ جزئي، وتقرير أخطاء قابل للتنزيل؛ وأي تغيير في المدخلات يبطل المعاينة.

## Scenario 4 — الربط بقيد سابق (V06، V24–V26، SC-003)

1. اختر سطر قيد `Posted` من `/api/AssetAccountingSources/entries`، واربطه بتخصيص لا يتجاوز المقدار المتاح؛ ووزّع سطرًا واحدًا على أصلين.
2. **المتوقع**: لا تعديل لسطر مرحّل ولا قيد مقابل، ومحاولة متجاوزة أو متزامنة تُرفض برمز `Assets.SourceAllocationExceeded`.

## Scenario 5 — الإدارة المستقلة والنقل والجرد (V19–V21)

1. غيّر موظف الأصل أو إدارته الإدارية → إدارة الأصل لا تتغير تلقائيًا.
2. نقل يغيّر الإدارة فقط أو يفرّغ حقلًا بطلب صريح → قيم From/To مثبتة في سجل النقل.
3. جرد بإدارة مشاهدة مختلفة عن إدارة الموظف → لقطة النظام لا تتغير بعد نقل الأصل لاحقًا.

## Scenario 6 — التحسين والعكس (V22–V23، V29–V30، SC-006)

1. اعتمد تحسينًا ورحّله → يزداد الصافي، وتبقى الكلفة التاريخية، ويظهر سطر إهلاك مميز للمكوّن.
2. عكس مصدر أولي له حركة لاحقة → رفض `Assets.SourceHasDependentTransactions`؛ وبعد التسوية → عكس متوازن، ويعود الأصل `Draft` بلا مصدر مع بقاء العرض التاريخي، ويُتاح تسجيل مصدر جديد (FR-028).

## Definition of Done (مختصر)

- صفوف [verification.md](verification.md) V01–V37 تمر، و`dotnet build` نظيف بلا warnings.
- OpenAPI وعميل TypeScript مولّدان ومُلتزمان؛ `npm run lint` و`design:check` يمران.
- baseline المخطط المحلي مُعاد تأسيسه عبر السكربت المعتمد؛ ولا تحرير يدوي لملفات EF المولدة.
- تحديث `tasks.md` بالمهام المنجزة، وتسجيل DEP الجديد (T003) وتحديث التوثيق المرتبط.
