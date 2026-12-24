# Penetration!

Одиночная аркадная 3D-игра о танковых боях с ботами. Реальные машины разных периодов, индивидуальная физика гусеничного движения, приятная графика, ангар и развитие техники. Не симулятор, не онлайн-сервис и не проект с обязательным охватом всей истории бронетехники.

## Начало работы

Локальный проект Unity 6000.7.1f1 с URP. Стартовая сцена ProvingGround показывает префаб Renault FT. Установка среды, команды сборки, Rider и Git LFS описаны в [DEVELOPMENT](docs/DEVELOPMENT.md). Проверенные результаты и путь к Windows Player приведены в [TEST_EXECUTION](docs/TEST_EXECUTION.md).

Разработка начинается с [AGENTS.md](AGENTS.md), [текущего состояния](docs/PROJECT_STATE.md) и [индекса](docs/INDEX.md).

## Проверка документации и выбор контекста

Из корня репозитория (Python 3.10+, только стандартная библиотека):

```powershell
python eng/doc_check.py
python eng/context_plan.py --list
python eng/context_plan.py --route bootstrap
python eng/context_plan.py --route physics
```

Маршрутизатор выводит пути и размер контекста, не читает содержимое за агента и не индексирует пользовательские данные. Полноценный семантический поиск не требуется для небольшого проекта.

- Продуктовые правила: [PROJECT_VISION](docs/PROJECT_VISION.md).
- Техническая схема: [ARCHITECTURE](docs/ARCHITECTURE.md).
- Этапы: [ROADMAP](docs/ROADMAP.md).
- Правила документации: [DOCUMENTATION_GOVERNANCE](docs/DOCUMENTATION_GOVERNANCE.md).
- Права на исходники и ассеты: [THIRD_PARTY](docs/THIRD_PARTY.md). Публичная лицензия ещё не утверждена; пакет для приватной разработки.
