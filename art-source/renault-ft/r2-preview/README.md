# Renault FT char canon · R2-PREVIEW

Экспериментальная модель французского Renault FT образца 1918 года с литой башней Girod и 37-мм SA18. Основной визуальный ориентир — музейная машина № 73523 из парижского Musée de l’Armée. Воссозданы внешние формы и основные детали. Однотонный оливковый цвет — рабочее художественное решение.

## Справочные материалы

- Профиль и детали машины № 73523 видны на фотографии музея. Фото Jean-Pol Grandmont позволяет сверить литьё башни, маску, носовые люки и крепёж. [Musée de l’Armée](https://www.musee-armee.fr/magazine/focus-sur-le-char-renault-ft.html) · [Wikimedia Commons, CC BY 4.0](https://commons.wikimedia.org/wiki/File:0_Char_Renault_FT_-_Mus%C3%A9e_de_l%27arm%C3%A9e_%C3%A0_Paris_2c.JPG)
- Периодический снимок пушечного FT из Сиссона подтверждает сочетание башни и короткой установки. [Архив The Tank Museum](https://tankmuseum.org/article/ft-17)
- Продольный разрез из *The Times History of The War*, 1919 год, том XIX, стр. 101, использован для компоновки корпуса, ходовой и хвоста. На схеме пулемётная версия. [Imperial War Museums, Q 27584, копия на Wikimedia Commons](https://commons.wikimedia.org/wiki/File:RenaultFT-17TankInternalLayoutDiagram.jpg)
- Association Renault Histoire приводит 4,10 м без хвоста, 5 м с хвостом, ширину 1,74 м и высоту 2,14 м. Техническая карточка UNABCC приводит длину 4,95 м, башмак шириной 0,34 м и 32 башмака на борт. Принят ориентир 5,00 × 1,74 × 2,14 м. Схема из девяти опорных катков на борт сверена по изданию *De Renault Frères à Renault*. [Renault Histoire](https://sites.google.com/view/associationrenaulthistoire/publications/1-renault-histoire-depuis-2001/renault-histoire-n-38---avril-2017/le-char-ft-17-naissance-d-une-legende) · [UNABCC](https://www.unabcc.org/app/download/8279600/Renault%2BFT17%2BFiche%2BTechnique.pdf) · [De Renault Frères à Renault](https://sites.google.com/view/revuesdrf/de-renault-freres-a-n-05---decembre-1972/06---le-char-leger-renault-type-ft)

Фотографии и схемы использованы для визуальной сверки. Геометрия и базовые материалы созданы в `model.py`.

## Исходник и экспорт

- `renault-ft-preview.blend` содержит модель и три студийные камеры. `renault-ft-preview.fbx` содержит модель и её иерархию. `renault-ft-materials.json` задаёт палитру Unity в sRGB с metallic и smoothness.
- Корень расположен в плоскости опоры. В Blender перед машины направлен по +Y, верх по +Z. Узлы `Turret_Yaw` и `Gun_Pitch_SA18` поворачиваются вокруг локальных Z и X соответственно. Корпус, башня, ствол, люки, тележки, катки, ведущие колёса и башмаки имеют отдельные узлы. `Muzzle` служит точкой привязки.
- Масштаб 1 единица = 1 м. FBX экспортирован с настройками `Z Forward`, `Y Up` и единицами сцены. Литая поверхность имеет процедурный микрорельеф в Blender. В Unity применены базовые URP-материалы по сохранённой палитре.
- `model.py` хранит размеры и формы конкретного Renault FT. Модуль `art-source/vehicle_modeling.py` предоставляет построение бронелистов, фасок, заклёпок, ленты траков, катков со ступицами, люков, решёток и крепежа.

Команда из корня проекта пересоздаёт `.blend` и `.fbx` и рендерит три ракурса в EEVEE на четырёх потоках.

```powershell
$blender = Join-Path $env:LOCALAPPDATA 'Programs/Blender/blender-5.2.5-windows-x64/blender.exe'
& $blender --background --factory-startup --threads 4 --python-exit-code 1 --python .\art-source\renault-ft\r2-preview\model.py -- --renders "$PWD/out/evidence/renault-ft/render"
& $blender --background --factory-startup --threads 4 --python-exit-code 1 --python .\art-source\renault-ft\r2-preview\verify_export.py -- .\art-source\renault-ft\r2-preview
```

## Проверка

Blender 5.2.5 LTS, рендеры 1000 × 660. После просмотра первого прогона устранены крупные зазоры между башмаками, отрыв моторной решётки от наклонной плиты и полоса фона на боковом виде. Уточнены форма хвоста, выхлоп и петли створок башенного люка. Правки сверены на итоговых ракурсах.

Габариты исходника 5,005 × 1,740 × 2,130 м. Повторный импорт FBX в Blender дал 5,003 × 1,740 × 2,130 м. Проверены 64 башмака, 18 опорных катков, слоты материалов траков, связи корпуса с башней и орудием и независимое движение их пивотов. Модель содержит 66 812 треугольников и 109 меш-объектов.

До и после выделения библиотеки совпал отпечаток геометрии, иерархии и слотов материалов повторно импортированного FBX. На трёх ракурсах изменилось менее 0,1% цветовых каналов. Средняя абсолютная разница для каждого ракурса находилась в том же диапазоне, что и при повторном рендере исходного `.blend`. Для нового сравнения экспортировать и отрендерить выбранную версию из Git, затем передать её результаты в `verify_export.py -- <папка модели> --reference <папка принятого FBX и кадров> --renders <папка новых кадров>`.

В Unity проверены габариты 5,003 × 1,740 × 2,130 м, отдельный корпусной коллайдер и движение башни и орудия при неподвижном корпусе. `RenaultFTIntegration.cs` содержит команды построения и проверки префаба, запускавшиеся из временной папки `Editor`. Рабочий префаб `Assets/Penetration/Prefabs/Vehicles/RenaultFT.prefab` установлен на ProvingGround. Player с моделью открывался через Direct3D 11 и завершился кодом 0. Обшивка, мелкий крепёж и внешние детали установки выполнены по фотографиям с визуальной оценкой размеров. Управление, анимация ходовой, LOD и дальнейшая отделка относятся к следующим этапам.

## Обновление R2

R2 сохраняет вариант 73523 с литой Girod и SA18. Исправлена геометрия фаски в узком носовом сечении, добавлены опоры бокового щита, подвижные поддерживающие ролики, пружины, крепёж и стыки. Старые имена файлов обмена сохранены для стабильного импорта. Составные коллайдеры и визуальная анимация находятся в Unity.

Генерация из корня репозитория в Blender 5.2.5 LTS и Python 3.10+.

```powershell
& $blender --background --factory-startup --threads 4 --python-exit-code 1 --python art-source/renault-ft/r2-preview/model.py
python art-source/renault-ft/r2-preview/textures.py
Copy-Item -LiteralPath art-source/renault-ft/r2-preview/renault-ft-preview.fbx -Destination Assets/Penetration/Art/Vehicles/RenaultFT/RenaultFT.fbx
```

После импорта выполнить **Penetration → Authoring → Regenerate Renault FT R2** или Unity `-executeMethod Penetration.EditorTools.RenaultFTAuthoring.Run`. [Ведомость приёмки](../../../docs/R2_ACCEPTANCE.md)
