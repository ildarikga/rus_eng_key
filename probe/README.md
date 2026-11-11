# Техническая проверка

Прототипы для Windows x64 / .NET Framework. Драйверы не устанавливают, клавиши не генерируют. Без аргументов — только диагностика.

Сборка из PowerShell в корне проекта:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /out:probe\KeyboardProbe.exe probe\KeyboardProbe.cs
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /out:probe\ClassProbe.exe probe\ClassProbe.cs src\IndicatorFlags.cs
```

Команды:

```powershell
.\probe\KeyboardProbe.exe                      # HID-инвентаризация
.\probe\KeyboardProbe.exe --led-test           # HidD_SetOutputReport, только VID 046D / PID C31C
.\probe\KeyboardProbe.exe --led-test-write     # WriteFile, только VID 046D / PID C31C
.\probe\ClassProbe.exe                         # QUERY_INDICATORS
.\probe\ClassProbe.exe --led-test              # SET_INDICATORS через KeyboardClass
```

LED-тест: включение на 4 секунды, выключение на 4 секунды, затем восстановление. Не нажимать клавиши Lock во время проверки. Восстановление выполняется в finally, но принудительное завершение процесса его не гарантирует.

## Результаты 11 ноября 2026

- K120 обнаружена: VID 046D, PID C31C, размер HID output report — 2 байта.
- Открытие HID с GENERIC_WRITE успешно.
- HidD_SetOutputReport и WriteFile вернули Win32=1 (ERROR_INVALID_FUNCTION). Управление LED через эти два пути не подтверждено.
- KeyboardClass0 открывается, QUERY_INDICATORS возвращает 01-00-00-00.
- SET_INDICATORS принят, но QUERY после команды возвращает прежнее значение. Это может быть тихий no-op; успех функции не считается подтверждением управления физическим LED.
- GetKeyState в процессе показал неизменные toggle states. Полная проверка отсутствия побочных эффектов, включая поведение Excel, ещё не проведена.
- Владелец подтвердил: физический Scroll LED загорался и гас. Управление через KeyboardClass без дополнительного драйвера на K120 подтверждено визуально.
- Первый KeyboardClass-тест ошибочно отправлял маски без Num Lock: логическое состояние было 2, маски 1/0/0. Это меняло соседний LED. Повторный тест отправлял 3/2/2, сохраняя Num Lock. В Set добавлена проверка сохранения Num/Caps перед записью. Полная аппаратная проверка всех комбинаций Num/Caps ещё не проведена.
- В последнем тесте (class-led-observed.log) владелец подтвердил переключение Scroll LED и неизменность Num Lock. Исходный Num Lock был выключен; проверка журнала прошла. Вариант с включённым Num Lock прошёл программную проверку ранее (class-led-fixed.log), но отдельное визуальное подтверждение этого варианта не зафиксировано.
- Первый запуск KeyboardProbe завершился необработанным исключением. Исправлено: ошибки выводятся в консоль, код завершения 1; повторный запуск не падает с необработанным исключением.

Журналы: led-test.log, write-test.log, class-query.log, class-led-test.log. Их результаты относятся к исходным тестовым запускам; последующие изменения исходников сами по себе не означают повторного аппаратного теста.

Проверка сохранения Num/Caps на записанном сценарии (во время теста пользователь не нажимает Lock-клавиши):

```powershell
.\probe\Test-IndicatorLog.ps1 -LogPath probe\class-led-test.log   # FAIL: первый ошибочный тест
.\probe\Test-IndicatorLog.ps1 -LogPath probe\class-led-retest.log # PASS: исправленный тест
```

## Ограничения

Последующее подтверждение владельца: в фоновом приложении Scroll LED следует РУС/ENG в разных окнах, Num Lock и Caps Lock работают штатно отдельно и вместе. Это подтверждение физического поведения, а не результат анализа журнала двухминутного запуска.

Успешный API-вызов не доказывает физического изменения LED. GetKeyState связан с состоянием очереди вызывающего потока, поэтому его снимки — вспомогательная проверка, не окончательное доказательство. Владелец позднее подтвердил восстановление после USB-переподключения, разблокировки и сна, а также обычное перемещение по ячейкам Excel. Результаты текущего приложения — в [../tests/README.md](../tests/README.md).
