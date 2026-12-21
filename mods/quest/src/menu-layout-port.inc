static HMUI::ImageView* CreateQuestLayoutSurface(
    UnityEngine::Transform* parent, UnityEngine::Vector2 size,
    UnityEngine::Color tint, bool visible) {
  if (!parent || !visible) return nullptr;
  auto* sprite = BSML::Utilities::ImageResources::GetWhitePixel();
  if (!sprite) sprite = BSML::Utilities::ImageResources::GetBlankSprite();
  if (!sprite) return nullptr;

  // Use Beat Saber's own HMUI ImageView and material for standalone menu
  // surfaces. Raw Unity Images in this view are rendering as un-tinted white.
  auto* image = BSML::Lite::CreateImage(
      parent, sprite, UnityEngine::Vector2(0.0f, 0.0f), size);
  if (!image) return nullptr;

  auto* rect = image->GetComponent<UnityEngine::RectTransform*>();
  if (rect) {
    rect->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
    rect->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
    rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
    rect->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
    rect->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
  }
  auto* layout = image->GetComponent<UnityEngine::UI::LayoutElement*>();
  if (!layout) layout = image->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>();
  if (layout) layout->set_ignoreLayout(true);

  image->set_useScriptableObjectColors(false);
  image->set_gradient(false);
  // HMUI.ImageView draws the final gradient from color0/color1. Setting only
  // color can leave the surface at its default near-black tint on Quest.
  image->set_color(tint);
  image->set_color0(tint);
  image->set_color1(tint);
  image->set_raycastTarget(false);
  image->get_transform()->SetAsFirstSibling();
  TrackMainMenuObject(image->get_gameObject());
  return image;
}
static void ConfigureQuestLayoutElement(
    UnityEngine::GameObject* object, float preferredWidth, float preferredHeight) {
  if (!object) return;
  auto* element = object->GetComponent<UnityEngine::UI::LayoutElement*>();
  if (!element) element = object->AddComponent<UnityEngine::UI::LayoutElement*>();
  if (!element) return;
  element->set_preferredWidth(preferredWidth);
  element->set_preferredHeight(preferredHeight);
  element->set_flexibleWidth(0.0f);
  element->set_flexibleHeight(0.0f);
}

static UnityEngine::UI::VerticalLayoutGroup* CreateQuestVerticalLayout(
    UnityEngine::Component* parent, const std::string& name,
    float width, float height, float spacing,
    UnityEngine::Color surfaceColor, bool drawSurface, int padding) {
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::VerticalLayoutGroup*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::LayoutElement*))
  };
  auto* object = UnityEngine::GameObject::New_ctor(StringW(name), componentTypes);
  if (!object) return nullptr;
  auto* rect = object->GetComponent<UnityEngine::RectTransform*>();
  auto* group = object->GetComponent<UnityEngine::UI::VerticalLayoutGroup*>();
  if (!rect || !group) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  rect->SetParent(parent->get_transform(), false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
  rect->set_sizeDelta(UnityEngine::Vector2(width, height));
  CreateQuestLayoutSurface(object->get_transform(), UnityEngine::Vector2(width, height), surfaceColor, drawSurface);
  group->set_spacing(spacing);
  group->set_childControlWidth(true);
  group->set_childControlHeight(false);
  group->set_childForceExpandWidth(true);
  group->set_childForceExpandHeight(false);
  group->set_padding(UnityEngine::RectOffset::New_ctor(padding, padding, padding, padding));
  ConfigureQuestLayoutElement(object, width, height);
  TrackMainMenuObject(object);
  return group;
}

static UnityEngine::UI::HorizontalLayoutGroup* CreateQuestHorizontalLayout(
    UnityEngine::Component* parent, const std::string& name,
    float width, float height, float spacing,
    UnityEngine::Color surfaceColor, bool drawSurface, int padding) {
  ArrayW<System::Type*> componentTypes{
      static_cast<System::Type*>(csTypeOf(UnityEngine::RectTransform*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::HorizontalLayoutGroup*)),
      static_cast<System::Type*>(csTypeOf(UnityEngine::UI::LayoutElement*))
  };
  auto* object = UnityEngine::GameObject::New_ctor(StringW(name), componentTypes);
  if (!object) return nullptr;
  auto* rect = object->GetComponent<UnityEngine::RectTransform*>();
  auto* group = object->GetComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
  if (!rect || !group) {
    UnityEngine::Object::Destroy(object);
    return nullptr;
  }
  rect->SetParent(parent->get_transform(), false);
  rect->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
  rect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
  rect->set_sizeDelta(UnityEngine::Vector2(width, height));
  CreateQuestLayoutSurface(object->get_transform(), UnityEngine::Vector2(width, height), surfaceColor, drawSurface);
  group->set_spacing(spacing);
  group->set_childControlWidth(false);
  group->set_childControlHeight(true);
  group->set_childForceExpandWidth(false);
  group->set_childForceExpandHeight(true);
  group->set_padding(UnityEngine::RectOffset::New_ctor(padding, padding, padding, padding));
  ConfigureQuestLayoutElement(object, width, height);
  TrackMainMenuObject(object);
  return group;
}

static HMUI::CurvedTextMeshPro* CreateQuestLayoutText(
    UnityEngine::Component* parent, StringW text, float fontSize,
    float width, float height,
    TMPro::TextAlignmentOptions alignment = TMPro::TextAlignmentOptions::Left) {
  auto* label = BSML::Lite::CreateText(
      parent->get_transform(), text, fontSize, UnityEngine::Vector2(0.0f, 0.0f),
      UnityEngine::Vector2(width, height));
  if (!label) return nullptr;
  // Set an explicit high-contrast foreground. CreateText inherits the game's
  // current TMP material/color state, which can be too dark for our navy cards.
  label->set_color(UnityEngine::Color(0.94f, 0.97f, 1.0f, 1.0f));
  label->set_alignment(alignment);
  ConfigureQuestLayoutElement(label->get_gameObject(), width, height);
  TrackMainMenuObject(label->get_gameObject());
  return label;
}

static UnityEngine::UI::Button* CreateQuestLayoutButton(
    UnityEngine::Component* parent, StringW text, float width, float height,
    std::function<void()> onClick,
    UnityEngine::Color tint = UnityEngine::Color(0.035f, 0.075f, 0.13f, 1.0f)) {
  auto* button = CreateQuestUIButton(
      parent->get_transform(), text, "PracticeButton",
      UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(width, height),
      std::move(onClick));
  if (!button) return nullptr;
  auto* buttonRect = button->GetComponent<UnityEngine::RectTransform*>();
  if (buttonRect) {
    const auto center = UnityEngine::Vector2(0.5f, 0.5f);
    buttonRect->set_anchorMin(center);
    buttonRect->set_anchorMax(center);
    buttonRect->set_pivot(center);
    buttonRect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
    buttonRect->set_sizeDelta(UnityEngine::Vector2(width, height));
  }
  ConfigureQuestLayoutElement(button->get_gameObject(), width, height);
  // HMUI.ImageView draws through color0/color1, not just its base color.
  auto* imageView = button->GetComponent<HMUI::ImageView*>();
  if (imageView) {
    imageView->set_useScriptableObjectColors(false);
    imageView->set_gradient(false);
    imageView->set_color(tint);
    imageView->set_color0(tint);
    imageView->set_color1(tint);
  }
  auto* image = button->GetComponent<UnityEngine::UI::Image*>();
  if (image) image->set_color(tint);
  button->set_transition(UnityEngine::UI::Selectable_Transition::None);
  BSML::Lite::ToggleButtonWordWrapping(button, false);
  BSML::Lite::SetButtonTextSize(button, 2.7f);
  TrackMainMenuObject(button->get_gameObject());
  return button;
}

static void BuildRiftPulseMenuQuestLayout(UnityEngine::Transform* root) {
  const auto clear = UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.0f);
  const auto blackGlass = UnityEngine::Color(0.008f, 0.018f, 0.036f, 0.94f);
  const auto redButton = UnityEngine::Color(0.94f, 0.30f, 0.36f, 0.98f);
  const auto blueButton = UnityEngine::Color(0.02f, 0.60f, 0.92f, 0.98f);
  const auto neutralButton = UnityEngine::Color(0.35f, 0.39f, 0.47f, 0.98f);

  // The PCVR menu is the design reference. Quest keeps its own curved
  // TextMeshPro/HMUI controls but uses the same rail, hub and three-card grid.
  chatCardStatusLabel = nullptr;
  bsrCardStatusLabel = nullptr;
  audioCardStatusLabel = nullptr;
  modulePreviewStatusLabel = nullptr;

  auto* page = CreateQuestVerticalLayout(
      root, "RiftPulse PCVR Reference Main Menu", 122.0f, 64.0f,
      0.2f, clear, false, 0);
  if (!page) return;

  auto* body = CreateQuestHorizontalLayout(
      page, "RiftPulse PCVR Reference Columns", 119.0f, 60.0f,
      3.0f, clear, false, 0);
  if (!body) return;

  auto* pairing = CreateQuestVerticalLayout(
      body, "RiftPulse Device Link", 27.0f, 60.0f,
      2.0f, blackGlass, true, 3);
  if (pairing) {
    CreateQuestLayoutText(pairing, "DEVICE LINK", 4.0f, 21.0f, 4.2f,
        TMPro::TextAlignmentOptions::Center);
    overview = CreateQuestLayoutText(
        pairing, "Generate a code, then enter it on app.riftpulse.me",
        2.2f, 21.0f, 6.0f, TMPro::TextAlignmentOptions::Center);
    codeButton = CreateQuestLayoutButton(
        pairing, isPaired ? StringW("DISCONNECT") : StringW("GENERATE PAIRING CODE"),
        21.0f, 5.5f, []() { PairingButtonClicked(); }, blueButton);
    CreateQuestLayoutText(pairing, "PAIRING CODE", 2.2f, 21.0f, 3.0f,
        TMPro::TextAlignmentOptions::Center);
    pairingCodeLabel = CreateQuestLayoutText(
        pairing, pairingCode.empty() ? StringW("-----") : StringW(pairingCode),
        5.5f, 21.0f, 6.0f, TMPro::TextAlignmentOptions::Center);
    accountPlanLabel = CreateQuestLayoutText(
        pairing, accountPlanStatusText, 2.0f, 21.0f, 4.0f,
        TMPro::TextAlignmentOptions::Center);
    premiumRefreshButton = CreateQuestLayoutButton(
        pairing, "REFRESH PLAN", 21.0f, 5.5f,
        []() { ForceRefreshWorldAudioConfig(); }, blueButton);
    checkButton = nullptr;
  }

  auto* mainCard = CreateQuestVerticalLayout(
      body, "RiftPulse Module Hub", 86.0f, 60.0f,
      3.0f, blackGlass, true, 3);
  if (mainCard) {
    auto* topRow = CreateQuestHorizontalLayout(
        mainCard, "RiftPulse Title And Settings", 80.0f, 8.0f,
        2.0f, clear, false, 0);
    if (topRow) {
      auto* titleColumn = CreateQuestVerticalLayout(
          topRow, "RiftPulse Title Column", 66.0f, 7.0f,
          0.1f, clear, false, 0);
      auto* settingsColumn = CreateQuestVerticalLayout(
          topRow, "RiftPulse Settings Column", 12.0f, 7.0f,
          0.1f, clear, false, 0);
      if (titleColumn) {
        heading = CreateQuestLayoutText(
            titleColumn, "RIFTPULSE", 5.6f, 64.0f, 6.5f,
            TMPro::TextAlignmentOptions::Center);
        instructions = nullptr;
      }
      if (settingsColumn) {
        CreateQuestLayoutButton(
            settingsColumn, "SETTINGS", 11.0f, 5.5f,
            []() { ShowModuleSettingsPage(); }, neutralButton);
      }
    }

    CreateQuestLayoutText(
        mainCard, "YOUR STREAM. THREE CONTROL CARDS.",
        2.2f, 80.0f, 3.5f, TMPro::TextAlignmentOptions::Center);

    const int installedModuleCount = (moduleInstalledChat ? 1 : 0) +
        (moduleInstalledBsr ? 1 : 0) + (moduleInstalledAudio ? 1 : 0);
    const float cardsWidth = installedModuleCount == 1 ? 27.0f :
        installedModuleCount == 2 ? 53.0f : 80.0f;
    if (installedModuleCount > 0) {
      auto* cardsRow = CreateQuestHorizontalLayout(
          mainCard, "RiftPulse Installed Module Cards", cardsWidth, 36.0f,
          3.0f, clear, false, 0);
      if (cardsRow) {
      auto createModuleCard = [&](const std::string& cardName,
          const std::string& title, const std::string& description,
          const std::string& featureLine,
          UnityEngine::UI::Button*& actionButton,
          std::function<void()> onConfigure) {
        auto* card = CreateQuestVerticalLayout(
            cardsRow, cardName, 24.5f, 34.0f, 2.0f,
            clear, false, 1);
        if (!card) return;
        CreateQuestLayoutText(card, StringW(title), 3.0f, 22.5f, 5.0f,
            TMPro::TextAlignmentOptions::Center);
        CreateQuestLayoutText(card, StringW(description), 1.8f, 22.5f, 6.0f,
            TMPro::TextAlignmentOptions::Center);
        CreateQuestLayoutText(card, StringW(featureLine), 1.8f, 22.5f, 6.0f,
            TMPro::TextAlignmentOptions::Center);
        actionButton = CreateQuestLayoutButton(
            card, "CONFIGURE", 20.5f, 5.5f,
            std::move(onConfigure), redButton);
      };

      if (moduleInstalledChat)
        createModuleCard(
            "RiftPulse Live Chat Card", "01  /  LIVE CHAT",
            "Twitch, TikTok, and YouTube chat.",
            "DISPLAY  /  COLORS  /  FILTERS",
            chatButton, []() { ShowChatPanelSettingsPage(); });
      if (moduleInstalledBsr)
        createModuleCard(
            "RiftPulse Song Requests Card", "02  /  SONG REQUESTS",
            "Commands, song requests, and queue.",
            "COMMAND  /  QUEUE  /  DOWNLOADS",
            bsrButton, []() { ShowBsrSettingsPage(); });
      if (moduleInstalledAudio)
        createModuleCard(
            "RiftPulse Audio Card", "03  /  AUDIO & EVENTS",
            "Text-to-speech and stream alerts.",
            "TEXT-TO-SPEECH  /  SOUND ALERTS",
            audioButton, []() { ShowAudioSettingsPage(); });
    }
    } else {
      CreateQuestLayoutText(mainCard, "NO OPTIONAL MODULES INSTALLED",
          3.0f, 72.0f, 6.0f, TMPro::TextAlignmentOptions::Center);
      CreateQuestLayoutText(mainCard, "Install RiftPulse Chat, Song Requests, or Audio to add a module card here.",
          2.1f, 72.0f, 6.0f, TMPro::TextAlignmentOptions::Center);
    }
  }
  RefreshPairingCodeLabel();
  RefreshModuleButtons();
}