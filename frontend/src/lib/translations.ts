// Centralized translations for Pavillon 46 — full FR/EN copy ported from the
// original Next.js project (lib/translations.js).

/**
 * The calendar year Pavillon 46 opens, as it appears in member-facing copy.
 *
 * Every FR/EN string that states the opening year interpolates this, so the
 * year is changed in one place. Each locale keeps its own phrasing around it
 * ("Ouverture 2028" / "Opening 2028"), because the grammar differs — only the
 * year itself is shared.
 *
 * The backend holds a matching constant, `SiteFacts.OpeningYear` in
 * backend/Pavillon46.Api/Models/SiteFacts.cs, which feeds the seeded opening
 * announcement and the newsletter AI system prompt. A TS bundle cannot import a
 * C# constant, and fetching this over the API would make the landing page's
 * headline copy wait on a network round trip — so the two are kept in sync by
 * hand. Change both together.
 */
export const OPENING_YEAR = '2028'

export type Language = 'fr' | 'en'

export interface HearAboutOptions {
  social: string
  friends: string
  press: string
  other: string
}

export interface CommonTranslations {
  legal: string
  privacy: string
  goBack: string
  haveCode: string
  alreadyMember: string
  press: string
  /** The footers' label before the publications' names ("Vu dans ELLE Suisse · Bilan"). */
  featuredIn: string
  opensInNewTab: string
  memberPortal: string
  byInvitation: string
  backToLogin: string
  /** What the FR / EN switch is, for screen readers. */
  language: string
}

export interface HomeTranslations {
  title: string
  description: string
  openingDate: string
  welcomeText: string
  sloganPart1: string
  sloganPart2: string
  sloganPart3: string
  joinButton: string
  footerText: string
}

export interface WaitlistTranslations {
  title: string
  description: string
  heading: string
  detailsStepDescription: string
  verifyStepDescription: string
  hearAboutLabel: string
  firstNameLabel: string
  lastNameLabel: string
  emailLabel: string
  postalCodeLabel: string
  postalCodeHint: string
  referralCodeLabel: string
  optionalTag: string
  referralToggle: string
  referralFromLink: string
  hearAboutOtherLabel: string
  phoneLabel: string
  countryCodeLabel: string
  codeLabel: string
  phoneHint: string
  codeSentHint: string
  phoneWillSendTo: string
  codeSentAnnouncement: string
  stepDetails: string
  stepSource: string
  stepPhone: string
  progressLabel: string
  stepDone: string
  stepCounter: string
  continueButton: string
  backButton: string
  backToHome: string
  sendCodeButton: string
  sendingCode: string
  verifyCode: string
  verifying: string
  submitting: string
  submitSuccess: string
  retrySubmit: string
  resendCode: string
  resendIn: string
  changeNumber: string
  codeResent: string
  resendAvailable: string
  phoneVerifiedRetry: string
  firstNameRequired: string
  lastNameRequired: string
  emailRequired: string
  emailInvalid: string
  postalCodeRequired: string
  postalCodeInvalid: string
  hearAboutValidationSelect: string
  phoneRequired: string
  phoneInvalid: string
  codeRequired: string
  codeIncomplete: string
  invalidCode: string
  codeExpired: string
  codeTooManyAttempts: string
  rateLimited: string
  verifyUnavailable: string
  verifyError: string
  errorMessage: string
  serverError: string
  hearAboutOptions: HearAboutOptions
}


export interface LoginTranslations {
  title: string
  description: string
  heading: string
  subtitle: string
  logoAlt: string
  accountPlaceholder: string
  passwordPlaceholder: string
  submitButton: string
  loading: string
  showPassword: string
  hidePassword: string
  validationError: string
  successMessage: string
  joinWaitlistLink: string
  failed: string
  /** The password was right, but the account is not active (403). */
  inactive: string
  /** Sign-in could not be attempted or answered: the network, the server. */
  unavailable: string
  // Forgot password page (routes on /forgot-password)
  forgotPasswordLink: string
  forgotTitle: string
  forgotDescription: string
  forgotHeading: string
  forgotSubtitle: string
  forgotEmailPlaceholder: string
  forgotSubmit: string
  forgotSending: string
  forgotSent: string
  forgotRateLimited: string
  forgotFailed: string
  forgotInvalidEmail: string
}

export interface DashboardTranslations {
  navOverview: string
  navReferral: string
  navReferrals: string
  navProfile: string
  navEvents: string
  signOut: string
  /** The browser tab's title for a page of the portal. `{page}` is the page's
   *  name: its label in the menu, or the newsletter being read. */
  pageTitle: string
  greeting: string
  memberLabel: string
  loading: string
  loadError: string
  copy: string
  copied: string
  copyLink: string
  linkCopied: string
  inviteWaysTitle: string
  inviteWaysSub: string
  inviteWaysEyebrow: string
  methodForm: string
  methodCode: string
  // Welcome (portal home)
  welcomeHeading: string
  welcomeSub: string
  // Set password (forced reset)
  setPwTitle: string
  setPwSubtitle: string
  newPassword: string
  confirmPassword: string
  setPwSubmit: string
  setPwSaving: string
  setPwMismatch: string
  setPwTooShort: string
  // Reset password (self-serve, via /reset-password?token=...)
  resetPwEyebrow: string
  resetPwTitle: string
  resetPwSubtitle: string
  resetPwSubmit: string
  resetPwSaving: string
  resetPwSuccess: string
  resetPwGoToLogin: string
  resetPwInvalidToken: string
  resetPwMissingToken: string
  resetPwRateLimited: string
  resetPwFailed: string
  resetPwPageTitle: string
  resetPwPageDescription: string
  welcomePwEyebrow: string
  welcomePwTitle: string
  welcomePwSubtitle: string
  welcomePwSubmit: string
  welcomePwSuccess: string
  welcomePwInvalidToken: string
  welcomePwPageTitle: string
  // Overview
  overviewTitle: string
  overviewSubtitle: string
  statReferrals: string
  statAccepted: string
  statBonus: string
  yourCode: string
  referralCardTitle: string
  referralCardText: string
  referralCardButton: string
  openingTitle: string
  openingText: string
  // Referral form
  referralTitle: string
  referralSubtitle: string
  fldFirstName: string
  fldLastName: string
  fldEmail: string
  fldPhone: string
  fldCity: string
  fldMessage: string
  fldTheirLanguage: string
  fldTheirLanguageHint: string
  submit: string
  submitting: string
  errRequiredName: string
  errRequiredContact: string
  errInvalidEmail: string
  errAlreadyReferred: string
  errReferralRateLimited: string
  errReferralFailed: string
  successTitle: string
  successText: string
  codeLabel: string
  applicationLabel: string
  shareLabel: string
  referAnother: string
  referSuccessTitle: string
  referSuccessBody: string
  rewardTitle: string
  rewardText: string
  rewardEyebrow: string
  rewardYou: string
  rewardGuest: string
  rewardMonthFree: string
  // My referrals
  referralsTitle: string
  referralsSubtitle: string
  referralsEmpty: string
  colName: string
  colContact: string
  colDate: string
  colStatus: string
  statusPending: string
  statusReviewing: string
  statusAccepted: string
  statusDeclined: string
  totalLabel: string
  acceptedLabel: string
  bonusLabel: string
  viewAll: string
  // Profile
  profileTitle: string
  profileSubtitle: string
  fldCountry: string
  fldLanguage: string
  emailReadonly: string
  save: string
  saving: string
  saved: string
  profileSaveError: string
  // Events
  eventsTitle: string
  eventsSubtitle: string
  eventsEmpty: string
  // Newsletters (member-side)
  navNewsletters: string
  newslettersEyebrow: string
  newslettersTitle: string
  newslettersSubtitle: string
  newslettersEmptyTitle: string
  newslettersEmptyHint: string
  newslettersReadMore: string
  newslettersPrefLabel: string
  newslettersSubscribed: string
  newslettersUnsubscribe: string
  newslettersUnsubscribed: string
  newslettersResubscribe: string
  newslettersDatePrefix: string
  newslettersOptOutSuccess: string
  newslettersOptInSuccess: string
  newslettersOptOutError: string
  newslettersOptInError: string
  newslettersBack: string
  // Newsletters (admin console: AI drafting, delete, send confirm)
  newsletterAiRateLimited: string
  newsletterAiUnusable: string
  newsletterAiFailed: string
  newsletterAiOverwriteConfirm: string
  newsletterDeleteConfirm: string
  newsletterDeleteFailed: string
  newsletterTestEmailsInvalid: string
  newsletterSendAllFailed: string
  newsletterAudienceUnknown: string
  // Newsletters (admin editor: panel headings)
  newsletterPanelDraftingTitle: string
  newsletterPanelMetadataTitle: string
  newsletterPanelFrenchTitle: string
  newsletterPanelEnglishTitle: string
  newsletterPanelPreviewTitle: string
  newsletterPanelActionsTitle: string
  // Newsletters (admin editor: field labels + validation)
  newsletterFieldTag: string
  newsletterFieldImageKeyword: string
  newsletterFieldCoverUrl: string
  newsletterFieldTitleFr: string
  newsletterFieldTitleEn: string
  newsletterFieldBodyFr: string
  newsletterFieldBodyEn: string
  newsletterRequiredMark: string
  newsletterFieldRequired: string
  // Newsletters (admin editor: unsaved-changes confirm)
  newsletterUnsavedTitle: string
  newsletterUnsavedBody: string
  newsletterUnsavedStay: string
  newsletterUnsavedLeave: string
  // Newsletters (admin editor: state explanations)
  newsletterSendNeedsPublish: string
  newsletterSendNeedsSave: string
  newsletterSentReadOnly: string
  // Newsletters (admin editor: action buttons)
  newsletterSave: string
  newsletterSaving: string
  newsletterSaved: string
  newsletterCancel: string
  newsletterDelete: string
  newsletterDeleting: string
  newsletterPublish: string
  newsletterUnpublish: string
  newsletterPublishing: string
  // Newsletters (admin list: columns)
  newsletterColDate: string
  newsletterColTitle: string
  newsletterColTag: string
  newsletterColStatus: string
  newsletterColRecipients: string
  newsletterColLastSent: string
  newsletterRecipientsFigureLabel: string
  // Newsletters (admin list: status filter options)
  newsletterFilterAll: string
  newsletterFilterDraft: string
  newsletterFilterPublished: string
  newsletterFilterSent: string
  // Newsletters (admin list: KPI cards)
  newsletterKpiDrafts: string
  newsletterKpiDraftsSub: string
  newsletterKpiPublished: string
  newsletterKpiPublishedSub: string
  newsletterKpiSent: string
  newsletterKpiSentSub: string
  // Newsletters (admin editor: cover-image state)
  //
  // The server never invents a cover URL: an empty `coverImageUrl` with a
  // `coverImageStatus` is "nobody has picked a photograph yet", and must render
  // as an explicit state rather than a broken image.
  newsletterCoverNone: string
  /** `{keyword}` — the search phrase the AI proposed. */
  newsletterCoverSearchHint: string
  newsletterCoverFailed: string
  /** `{name}` — Unsplash's API terms require crediting the photographer
   *  wherever the photo is shown, so this is not optional decoration. */
  newsletterCoverCredit: string
  // Newsletters (admin, shared vocabulary)
  //
  // These seven were duplicated verbatim in local copy maps inside
  // AdminNewsletterEditor / AdminNewslettersSection / NewsletterSendConfirmModal
  // — the same words, defined two or three times, free to drift apart. They are
  // keys so a wording change lands everywhere at once.
  //
  // The singular status labels are NOT the same strings as newsletterKpi* /
  // newsletterFilter*, which are plurals ("Brouillons") and read wrong on a
  // single row's pill.
  newsletterStatusDraft: string
  newsletterStatusPublished: string
  newsletterStatusSent: string
  newsletterUntitled: string
  newsletterKicker: string
  newsletterClose: string
  /** Short busy label. `newsletterListLoading` is the fuller sentence for the
   *  list's own loading state. */
  newsletterBusy: string
  // Newsletters (admin list: empty / loading / error states)
  newsletterListEmptyTitle: string
  newsletterListEmptyBody: string
  newsletterListEmptyCta: string
  newsletterListLoading: string
  newsletterListRetry: string
  // Newsletters (admin send flow)
  newsletterSendModalTitle: string
  newsletterSendSummary: string
  newsletterSendRecipientCount: string
  newsletterSendRecipientCountOne: string
  newsletterSendTestLabel: string
  newsletterSendTestHint: string
  newsletterSendTestAction: string
  newsletterSendAllAction: string
  newsletterSendTypedConfirm: string
  newsletterSendOutcomeAllSent: string
  newsletterSendOutcomePartial: string
  newsletterSendOutcomeAllFailed: string
  newsletterSendFailedListHint: string
  newsletterSendResendFailed: string
  newsletterSendIrreversible: string
  // Newsletters (member page)
  newslettersRetry: string
  newslettersListLabel: string
  newslettersPublishedOn: string
  // My interests (member page)
  navInterests: string
  interestsEyebrow: string
  interestsTitle: string
  interestsWhy: string
  interestsHint: string
  interestsOtherFamily: string
  interestsSelectedNone: string
  interestsSelectedOne: string
  interestsSelectedMany: string
  interestsUnsaved: string
  interestsSave: string
  interestsSaving: string
  interestsSaved: string
  interestsUnchanged: string
  interestsLoadError: string
  interestsSaveError: string
  interestsRateLimited: string
  interestsRequired: string
  interestsCatalogueChanged: string
  interestsReload: string
  interestsRetry: string
  interestsComingSoonTitle: string
  interestsComingSoonText: string
  interestsContactTitle: string
  interestsContactText: string
}

export interface PressTranslations {
  title: string
  description: string
  eyebrow: string
  heading: string
  intro: string
  listLabel: string
  readArticle: string
  /** Under a publication whose article cannot be read online (no link is shown). */
  notOnline: string
  inFrench: string
  inEnglish: string
}

export interface ThankYouTranslations {
  title: string
  description: string
  heading: string
  message1: string
  message2: string
  bookHeading: string
  bookBody: string
  bookCta: string
  bookNote: string
}

export interface LegalOrPrivacyTranslations {
  title: string
  description: string
  heading: string
  lastUpdated: string
  intro?: string
  section1Title: string
  section1Content: string
  section2Title: string
  section2Content: string
  section3Title: string
  section3Content: string
  section4Title: string
  section4Content: string
  section5Title: string
  section5Content: string
  section6Title: string
  section6Content: string
  section7Title: string
  section7Content: string
  section8Title: string
  section8Content: string
  section9Title: string
  section9Content: string
  contactEmail: string
  location: string
}

export interface BookingTranslations {
  // A meeting is requested here, then approved or declined by the team. The
  // wording that says so (heading, lede, ways to meet, place, "Send my
  // request", "Request sent") is provisional: the club will send its own.
  title: string
  description: string
  eyebrow: string
  headingStart: string
  headingAccent: string
  lede: string
  inviteGreeting: string
  inviteInvalid: string
  durationLabel: string
  durationValue: string
  placeLabel: string
  placeValue: string
  codeLabel: string
  timeZoneNote: string
  stepsLabel: string
  stepDay: string
  stepTime: string
  stepDetails: string
  chooseDay: string
  prevMonth: string
  nextMonth: string
  legendAvailable: string
  legendFull: string
  legendClosed: string
  dayAvailable: string
  dayAvailableOne: string
  dayFull: string
  dayClosed: string
  today: string
  calendarHelp: string
  chooseTime: string
  chooseDayFirst: string
  morning: string
  afternoon: string
  noSlots: string
  noAvailability: string
  nextAvailable: string
  loading: string
  loadError: string
  retry: string
  yourDetails: string
  selectedSlot: string
  change: string
  firstName: string
  lastName: string
  email: string
  phone: string
  phoneHint: string
  message: string
  optional: string
  messagePlaceholder: string
  lockedHint: string
  sendRequest: string
  sendingRequest: string
  errFirstName: string
  errLastName: string
  errEmail: string
  errPhone: string
  errMessage: string
  errPlace: string
  errTaken: string
  /** The time is free, but nobody who meets the way asked for is. */
  errTypeTaken: string
  errRateLimited: string
  errGeneric: string
  doneEyebrow: string
  doneHeading: string
  doneHeadingNoName: string
  doneBody: string
  backHome: string
  contactLine: string
  meetingTypeLegend: string
  /** Under the ways to meet, when the time chosen cannot be held every way on offer. */
  meetingTypesLimited: string
  typeVideo: string
  typeVideoHint: string
  typeAddress: string
  typeAddressHint: string
  typeHotel: string
  typeHotelHint: string
  typeInPerson: string
  typeInPersonHint: string
  typePhone: string
  typePhoneHint: string
  /** The one field under the ways to meet, for an address or a hotel. */
  placeAddressLabel: string
  placeAddressPlaceholder: string
  placeHotelLabel: string
  placeHotelPlaceholder: string
  formatLabel: string
  videoValue: string
  phoneValue: string
  phoneHintCall: string
  lockedHintLink: string
  linkInvalidOpen: string
  waitlistLede: string
  waitlistEyebrow: string
  waitlistHeading: string
  waitlistBody: string
  waitlistJoin: string
  waitlistAlready: string
  waitlistAlreadyBody: string
  waitlistSend: string
  waitlistSending: string
  waitlistSent: string
  waitlistSendAgain: string
  waitlistErrGeneric: string
  linkInvalid: string
}

export interface Translations {
  common: CommonTranslations
  home: HomeTranslations
  waitlist: WaitlistTranslations
  login: LoginTranslations
  dashboard: DashboardTranslations
  thankYou: ThankYouTranslations
  booking: BookingTranslations
  privacy: LegalOrPrivacyTranslations
  legal: LegalOrPrivacyTranslations
  press: PressTranslations
}

export const translations: Record<Language, Translations> = {
  fr: {
    common: {
      legal: 'Mentions légales',
      privacy: 'Politique de confidentialité',
      goBack: '← Retour',
      haveCode: "J'ai un code",
      alreadyMember: 'Déjà membre ?',
      press: 'Presse',
      featuredIn: 'Vu dans',
      opensInNewTab: "s'ouvre dans un nouvel onglet",
      memberPortal: 'Espace membre',
      byInvitation: 'Sur invitation',
      backToLogin: 'Retour à la connexion',
      language: 'Langue',
    },
    home: {
      title: 'Pavillon 46',
      description: 'Bienvenue au Pavillon 46 - La vie pleine de couleurs',
      openingDate: `Ouverture ${OPENING_YEAR}`,
      welcomeText: 'Bienvenue au',
      sloganPart1: 'La vie',
      sloganPart2: 'pleine de',
      sloganPart3: 'couleurs',
      joinButton: "Rejoindre la liste d'attente",
      footerText: "Accès sur invitation, avec un nombre limité de membres",
    },
    waitlist: {
      title: "Rejoindre la liste d'attente - Pavillon 46",
      description: "Rejoignez la liste d'attente pour Pavillon 46",
      heading: "Quelque chose d'unique se profile",
      detailsStepDescription: 'Faisons connaissance.',
      verifyStepDescription: 'Pour finir, vérifions votre numéro de mobile.',
      hearAboutLabel: 'Comment avez-vous entendu parler du Pavillon 46\u00a0?',
      firstNameLabel: 'Prénom',
      lastNameLabel: 'Nom',
      emailLabel: 'Adresse e-mail',
      postalCodeLabel: 'Code postal',
      postalCodeHint: 'Pas de code postal là où vous vivez\u00a0? Indiquez votre ville.',
      referralCodeLabel: 'Code de parrainage',
      optionalTag: 'facultatif',
      referralToggle: "J'ai un code de parrainage",
      referralFromLink: "Ajouté depuis votre lien d'invitation.",
      hearAboutOtherLabel: 'Précisez',
      phoneLabel: 'Numéro de mobile',
      countryCodeLabel: 'Indicatif du pays',
      codeLabel: 'Code reçu par SMS',
      phoneHint: 'Nous vous enverrons un code par SMS.',
      codeSentHint: 'Code envoyé au {number}. Il arrive en général en quelques secondes.',
      codeSentAnnouncement: 'Code envoyé. Saisissez le code reçu par SMS.',
      phoneWillSendTo: 'Le code sera envoyé au {number} ({country}).',
      stepDetails: 'Coordonnées',
      stepSource: 'Source',
      stepPhone: 'Mobile',
      progressLabel: "Progression de l'inscription",
      stepDone: 'étape terminée',
      stepCounter: 'Étape {current} sur {total}',
      continueButton: 'Continuer',
      backButton: 'Retour',
      backToHome: "Retour à l'accueil",
      sendCodeButton: 'Envoyer le code',
      sendingCode: 'Envoi du code…',
      verifyCode: 'Confirmer',
      verifying: 'Vérification…',
      submitting: 'Inscription…',
      submitSuccess: 'Demande envoyée',
      retrySubmit: 'Réessayer',
      resendCode: 'Renvoyer le code',
      resendIn: '(dans {seconds}\u00a0s)',
      changeNumber: 'Modifier le numéro',
      codeResent: 'Un nouveau code vous a été envoyé.',
      resendAvailable: 'Vous pouvez demander un nouveau code.',
      phoneVerifiedRetry: "Votre numéro est vérifié\u00a0: il ne reste qu'à envoyer votre demande.",
      firstNameRequired: 'Indiquez votre prénom.',
      lastNameRequired: 'Indiquez votre nom.',
      emailRequired: 'Indiquez votre adresse e-mail.',
      emailInvalid: 'Cette adresse e-mail semble incomplète (ex.\u00a0: nom@exemple.ch).',
      postalCodeRequired: 'Indiquez votre code postal.',
      postalCodeInvalid: 'Ce code postal ne semble pas valide.',
      hearAboutValidationSelect: 'Choisissez une réponse pour continuer.',
      phoneRequired: 'Indiquez votre numéro de mobile.',
      phoneInvalid: "Ce numéro ne semble pas valide. Vérifiez l'indicatif et le numéro.",
      codeRequired: 'Saisissez le code reçu par SMS.',
      codeIncomplete: 'Saisissez le code complet reçu par SMS.',
      invalidCode: 'Ce code ne correspond pas. Vérifiez le SMS et réessayez.',
      codeExpired: 'Ce code a expiré. Demandez-en un nouveau ci-dessous.',
      codeTooManyAttempts: "Trop d'essais pour ce code. Demandez-en un nouveau ci-dessous.",
      rateLimited: 'Trop de tentatives. Patientez quelques minutes, puis réessayez.',
      verifyUnavailable: 'La vérification est momentanément indisponible. Réessayez dans un instant.',
      verifyError: "Le SMS n'a pas pu être envoyé. Vérifiez le numéro, puis réessayez dans quelques minutes.",
      errorMessage: "Votre demande n'a pas pu être envoyée. Réessayez dans un instant.",
      serverError: 'Impossible de joindre le serveur. Vérifiez votre connexion internet, puis réessayez.',
      hearAboutOptions: {
        social: 'Réseaux sociaux',
        friends: 'Famille et amis',
        press: 'Dans la presse',
        other: 'Autre',
      },
    },
    login: {
      title: 'Connexion membre — Pavillon 46',
      description: "Connectez-vous à l'espace membre Pavillon 46",
      heading: 'Espace membre',
      subtitle: 'Connectez-vous pour retrouver votre univers privé.',
      logoAlt: 'PAVILLON 46',
      accountPlaceholder: 'Adresse e-mail',
      passwordPlaceholder: 'Mot de passe',
      submitButton: 'Se connecter',
      loading: 'Connexion…',
      showPassword: 'Afficher',
      hidePassword: 'Masquer',
      validationError: 'Veuillez saisir votre adresse e-mail et votre mot de passe.',
      successMessage: 'Portail privé en cours de finalisation. Votre accès sera activé très bientôt.',
      joinWaitlistLink: "Pas encore membre\u00a0? Rejoindre la liste d'attente",
      failed: 'Adresse e-mail ou mot de passe incorrect.',
      inactive: "Ce compte n'est pas actif. Veuillez contacter le Pavillon 46.",
      unavailable: 'La connexion est impossible pour le moment. Veuillez réessayer dans un instant.',
      forgotPasswordLink: 'Mot de passe oublié\u00a0?',
      forgotTitle: 'Mot de passe oublié — Pavillon 46',
      forgotDescription: 'Réinitialisez votre mot de passe Pavillon 46.',
      forgotHeading: 'Mot de passe oublié',
      forgotSubtitle: "Saisissez votre adresse e-mail et nous vous enverrons un lien de réinitialisation.",
      forgotEmailPlaceholder: 'Votre adresse e-mail',
      forgotSubmit: 'Envoyer le lien',
      forgotSending: 'Envoi en cours…',
      forgotSent: "Si un compte existe avec cette adresse, nous vous avons envoyé un lien.",
      forgotRateLimited: 'Trop de tentatives. Réessayez dans quelques minutes.',
      forgotFailed: 'Une erreur est survenue. Réessayez.',
      forgotInvalidEmail: 'Veuillez saisir une adresse e-mail valide.',
    },
    dashboard: {
      navOverview: 'Accueil',
      navReferral: 'Parrainer',
      navReferrals: 'Mes parrainages',
      navProfile: 'Profil',
      navEvents: 'Actualités',
      signOut: 'Se déconnecter',
      pageTitle: '{page} — Pavillon 46',
      greeting: 'Bonjour,',
      memberLabel: 'Membre fondateur',
      loading: 'Chargement…',
      loadError: 'Impossible de charger les données. Veuillez réessayer.',
      copy: 'Copier',
      copied: 'Copié',
      copyLink: 'Copier le lien',
      linkCopied: 'Lien copié',
      inviteWaysTitle: "Deux façons d'inviter",
      inviteWaysSub: 'Parrainez une personne en indiquant ses coordonnées, ou partagez votre code personnel.',
      inviteWaysEyebrow: 'Inviter',
      methodForm: 'Avec ses coordonnées',
      methodCode: 'Avec votre code',
      welcomeHeading: 'Bienvenue au Pavillon 46,',
      welcomeSub: 'Votre espace membre privé. Parrainez une personne de confiance.',
      setPwTitle: 'Définissez votre mot de passe',
      setPwSubtitle: 'Pour votre sécurité, choisissez un nouveau mot de passe avant de continuer.',
      newPassword: 'Nouveau mot de passe',
      confirmPassword: 'Confirmer le mot de passe',
      setPwSubmit: 'Enregistrer et continuer',
      setPwSaving: 'Enregistrement…',
      setPwMismatch: 'Les mots de passe ne correspondent pas.',
      setPwTooShort: 'Le mot de passe doit contenir au moins 8 caractères.',
      resetPwEyebrow: 'Réinitialisation',
      resetPwTitle: 'Nouveau mot de passe',
      resetPwSubtitle: 'Choisissez un nouveau mot de passe pour votre compte.',
      resetPwSubmit: 'Enregistrer le mot de passe',
      resetPwSaving: 'Enregistrement…',
      resetPwSuccess: 'Votre mot de passe a été mis à jour. Vous pouvez maintenant vous connecter.',
      resetPwGoToLogin: 'Se connecter',
      resetPwInvalidToken: 'Ce lien est invalide ou a expiré. Demandez un nouveau lien.',
      resetPwMissingToken: 'Ce lien de réinitialisation est incomplet.',
      resetPwRateLimited: 'Trop de tentatives. Réessayez plus tard.',
      resetPwFailed: "Impossible d'enregistrer le mot de passe. Réessayez.",
      resetPwPageTitle: 'Réinitialiser le mot de passe — Pavillon 46',
      resetPwPageDescription: 'Choisissez un nouveau mot de passe pour votre compte Pavillon 46.',
      welcomePwEyebrow: 'Bienvenue',
      welcomePwTitle: 'Bienvenue au Pavillon 46',
      welcomePwSubtitle: 'Choisissez votre mot de passe pour ouvrir votre espace membre.',
      welcomePwSubmit: 'Choisir ce mot de passe',
      welcomePwSuccess: 'Votre mot de passe est enregistré. Bienvenue\u00a0! Vous pouvez maintenant vous connecter.',
      welcomePwInvalidToken: 'Ce lien de bienvenue a expiré ou a déjà servi. Demandez un nouveau lien avec «\u00a0Mot de passe oublié\u00a0».',
      welcomePwPageTitle: 'Bienvenue — Pavillon 46',
      overviewTitle: 'Votre espace membre',
      overviewSubtitle: 'Bienvenue dans le cercle privé du Pavillon 46.',
      statReferrals: 'Parrainages',
      statAccepted: 'Acceptés',
      statBonus: 'Mois offerts',
      yourCode: 'Votre code de parrainage',
      referralCardTitle: 'Parrainez une personne de confiance',
      referralCardText: "L'accès au Pavillon 46 se fait sur invitation. Parrainez une personne — à la signature de son contrat, vous recevez chacun un mois offert.",
      referralCardButton: 'Parrainer maintenant',
      openingTitle: `Ouverture ${OPENING_YEAR}`,
      openingText: `Le Pavillon 46 ouvrira ses portes en ${OPENING_YEAR} à La Croix-sur-Lutry. Les membres bénéficient d'un accès prioritaire.`,
      referralTitle: 'Parrainer un membre fondateur',
      referralSubtitle: 'Recommandez une personne de confiance\u00a0: notre équipe prendra contact avec elle.',
      fldFirstName: 'Prénom',
      fldLastName: 'Nom',
      fldEmail: 'Adresse e-mail',
      fldPhone: 'Numéro de téléphone',
      fldCity: 'Ville',
      fldMessage: 'Message (facultatif)',
      fldTheirLanguage: 'Sa langue',
      fldTheirLanguageHint: 'Nous lui écrirons dans cette langue.',
      submit: 'Envoyer le parrainage',
      submitting: 'Envoi…',
      errRequiredName: 'Veuillez indiquer son prénom et son nom.',
      errRequiredContact: 'Veuillez indiquer au moins une adresse e-mail ou un numéro de téléphone.',
      errInvalidEmail: 'Cette adresse e-mail ne semble pas valide.',
      errAlreadyReferred: 'Vous avez déjà parrainé cette personne.',
      errReferralRateLimited: "Vous avez envoyé de nombreux parrainages aujourd'hui. Merci de réessayer demain.",
      errReferralFailed: "Le parrainage n'a pas pu être envoyé. Veuillez réessayer.",
      successTitle: 'Parrainage enregistré',
      successText: 'Votre recommandation a bien été transmise. Voici votre code de parrainage.',
      codeLabel: 'Code de parrainage',
      applicationLabel: 'Référence de candidature',
      shareLabel: 'Lien de partage',
      referAnother: 'Parrainer une autre personne',
      referSuccessTitle: 'Parrainage envoyé',
      referSuccessBody: 'Vous avez parrainé {name} avec succès. Nous prendrons contact avec cette personne très prochainement.',
      rewardTitle: 'Un mois offert, pour vous deux',
      rewardText: "Lorsque la personne que vous parrainez signe son contrat de membre, vous et votre invité bénéficiez chacun d'un mois offert.",
      rewardEyebrow: 'Récompense de parrainage',
      rewardYou: 'Vous',
      rewardGuest: 'Votre invité',
      rewardMonthFree: '1 mois offert',
      referralsTitle: 'Mes parrainages',
      referralsSubtitle: 'Suivez les candidatures des personnes que vous avez parrainées.',
      referralsEmpty: "Vous n'avez encore parrainé personne.",
      colName: 'Nom',
      colContact: 'Contact',
      colDate: 'Date',
      colStatus: 'Statut',
      statusPending: 'En attente',
      statusReviewing: "À l'étude",
      statusAccepted: 'Accepté',
      statusDeclined: 'Non retenu',
      totalLabel: 'Total',
      acceptedLabel: 'Acceptés',
      bonusLabel: 'Mois offerts',
      viewAll: 'Tout voir',
      profileTitle: 'Mon profil',
      profileSubtitle: 'Gérez vos informations personnelles.',
      fldCountry: 'Pays',
      fldLanguage: 'Langue préférée',
      emailReadonly: 'Votre adresse e-mail ne peut pas être modifiée ici. Pour la changer, veuillez contacter le Pavillon 46.',
      save: 'Enregistrer',
      saving: 'Enregistrement…',
      saved: 'Modifications enregistrées',
      profileSaveError: "Vos modifications n'ont pas pu être enregistrées. Veuillez réessayer.",
      eventsTitle: 'Actualités & événements',
      eventsSubtitle: 'Les nouvelles réservées aux membres du Pavillon 46.',
      eventsEmpty: 'Aucune actualité pour le moment.',
      navNewsletters: 'Newsletters',
      newslettersEyebrow: 'Récits',
      newslettersTitle: 'Nos newsletters',
      newslettersSubtitle: 'Textes courts partagés avec les membres.',
      newslettersEmptyTitle: "Rien à lire pour l'instant",
      newslettersEmptyHint: 'La prochaine newsletter arrivera bientôt.',
      newslettersReadMore: 'Lire',
      newslettersPrefLabel: 'Newsletters par e-mail',
      newslettersSubscribed: 'Vous recevez nos newsletters par e-mail.',
      newslettersUnsubscribe: 'Se désabonner',
      newslettersUnsubscribed: 'Vous ne recevez plus nos newsletters par e-mail.',
      newslettersResubscribe: 'Se réabonner',
      newslettersDatePrefix: 'Publiée le',
      newslettersOptOutSuccess: 'Désabonnement confirmé.',
      newslettersOptInSuccess: 'Réabonnement confirmé.',
      newslettersOptOutError: 'Le désabonnement a échoué. Veuillez réessayer.',
      newslettersOptInError: 'Le réabonnement a échoué. Veuillez réessayer.',
      newslettersBack: 'Retour',
      newsletterAiRateLimited: 'Trop de brouillons générés. Réessayez dans quelques minutes.',
      newsletterAiUnusable:
        "L'IA n'a pas produit de brouillon exploitable. Reformulez votre brief.",
      newsletterAiFailed: 'Génération impossible. Veuillez réessayer.',
      newsletterAiOverwriteConfirm: 'Remplacer le contenu déjà saisi ?',
      newsletterDeleteConfirm: 'Confirmer la suppression ?',
      newsletterDeleteFailed: 'Suppression impossible.',
      newsletterTestEmailsInvalid: 'Aucune adresse valide détectée.',
      newsletterSendAllFailed: "Tous les envois ont échoué. Consultez le journal d'envoi.",
      newsletterAudienceUnknown: 'Nombre de destinataires indisponible.',
      newsletterPanelDraftingTitle: 'Rédaction assistée',
      newsletterPanelMetadataTitle: 'Métadonnées',
      newsletterPanelFrenchTitle: 'Texte français',
      newsletterPanelEnglishTitle: 'Texte anglais',
      newsletterPanelPreviewTitle: 'Aperçu',
      newsletterPanelActionsTitle: 'Actions',
      newsletterFieldTag: 'Rubrique',
      newsletterFieldImageKeyword: "Mot-clé de l'image",
      newsletterFieldCoverUrl: 'URL de la couverture',
      newsletterFieldTitleFr: 'Titre (français)',
      newsletterFieldTitleEn: 'Titre (anglais)',
      newsletterFieldBodyFr: 'Texte (français)',
      newsletterFieldBodyEn: 'Texte (anglais)',
      newsletterRequiredMark: '*',
      newsletterFieldRequired: 'Ce champ est requis avant publication.',
      newsletterUnsavedTitle: 'Quitter sans enregistrer ?',
      newsletterUnsavedBody:
        'Les modifications de cette newsletter ne sont pas encore enregistrées. Elles seront perdues si vous quittez maintenant.',
      newsletterUnsavedStay: 'Rester sur la page',
      newsletterUnsavedLeave: 'Quitter sans enregistrer',
      newsletterSendNeedsPublish:
        "Publiez la newsletter avant de l'envoyer : seule une newsletter publiée peut partir aux membres.",
      newsletterSendNeedsSave:
        "Enregistrez vos modifications avant l'envoi : la newsletter part telle qu'elle est enregistrée, pas telle qu'elle s'affiche.",
      newsletterSentReadOnly:
        'Cette newsletter a été envoyée. Son contenu est figé pour rester fidèle à ce que les membres ont reçu.',
      newsletterSave: 'Enregistrer',
      newsletterSaving: 'Enregistrement…',
      newsletterSaved: 'Enregistré',
      newsletterCancel: 'Annuler',
      newsletterDelete: 'Supprimer',
      newsletterDeleting: 'Suppression…',
      newsletterPublish: 'Publier',
      newsletterUnpublish: 'Retirer la publication',
      newsletterPublishing: 'Publication…',
      newsletterColDate: 'Date',
      newsletterColTitle: 'Titre',
      newsletterColTag: 'Rubrique',
      newsletterColStatus: 'Statut',
      newsletterColRecipients: 'Destinataires',
      newsletterColLastSent: 'Dernier envoi',
      newsletterRecipientsFigureLabel: '{sent} envois aboutis sur {total} destinataires',
      newsletterFilterAll: 'Tous les statuts',
      newsletterFilterDraft: 'Brouillons',
      newsletterFilterPublished: 'Publiées',
      newsletterFilterSent: 'Envoyées',
      newsletterKpiDrafts: 'Brouillons',
      newsletterKpiDraftsSub: "en cours d'écriture",
      newsletterKpiPublished: 'Publiées',
      newsletterKpiPublishedSub: 'prêtes à envoyer',
      newsletterKpiSent: 'Envoyées',
      newsletterKpiSentSub: 'parties aux membres',
      newsletterCoverNone: 'Aucune couverture choisie.',
      newsletterCoverSearchHint:
        'Cherchez « {keyword} » sur Unsplash, puis collez l’URL de l’image ci-dessus.',
      newsletterCoverFailed: 'Cette URL ne charge pas. Vérifiez-la ou choisissez une autre image.',
      newsletterCoverCredit: 'Photo : {name}',
      newsletterStatusDraft: 'Brouillon',
      newsletterStatusPublished: 'Publiée',
      newsletterStatusSent: 'Envoyée',
      newsletterUntitled: '(sans titre)',
      newsletterKicker: 'Éditorial',
      newsletterClose: 'Fermer',
      newsletterBusy: 'Chargement…',
      newsletterListEmptyTitle: 'Aucune newsletter',
      newsletterListEmptyBody: 'Rédigez le premier texte que les membres recevront.',
      newsletterListEmptyCta: 'Nouvelle newsletter',
      newsletterListLoading: 'Chargement des newsletters…',
      newsletterListRetry: 'Réessayer',
      newsletterSendModalTitle: 'Envoyer aux membres',
      newsletterSendSummary: 'Objet : « {subject} » — expédié depuis {sender}.',
      newsletterSendRecipientCount:
        '{count} membres actifs et abonnés recevront cette newsletter.',
      newsletterSendRecipientCountOne:
        'Un seul membre actif et abonné recevra cette newsletter.',
      newsletterSendTestLabel: 'Envoi de test',
      newsletterSendTestHint:
        "Une ou plusieurs adresses, séparées par des virgules. Seules ces adresses reçoivent la newsletter ; le statut et l'historique restent inchangés.",
      newsletterSendTestAction: 'Envoyer le test ({count})',
      newsletterSendAllAction: 'Envoyer à tous les membres',
      newsletterSendTypedConfirm:
        "Saisissez le titre exact de la newsletter pour confirmer l'envoi : {title}",
      newsletterSendOutcomeAllSent: 'Newsletter remise à {count} membres.',
      newsletterSendOutcomePartial: '{sent} envois aboutis, {failed} en échec.',
      newsletterSendOutcomeAllFailed: "Aucun envoi n'a abouti.",
      newsletterSendFailedListHint: 'Les adresses concernées sont listées ci-dessous.',
      newsletterSendResendFailed: 'Renvoyer aux {count} adresses en échec',
      newsletterSendIrreversible:
        'Un envoi ne peut pas être annulé : les messages partent immédiatement.',
      newslettersRetry: 'Réessayer',
      newslettersListLabel: 'Liste des newsletters',
      newslettersPublishedOn: 'Publiée le {date}',
      navInterests: "Mes centres d'intérêt",
      interestsEyebrow: 'Vos passions',
      interestsTitle: "Mes centres d'intérêt",
      interestsWhy:
        "Le club s'en inspire pour vous convier à ce que vous aimez, et pour réunir les membres qui partagent les mêmes passions.",
      interestsHint: 'Choisissez-en autant que vous le souhaitez\u00a0; vous pourrez les changer à tout moment.',
      interestsOtherFamily: 'Autres',
      interestsSelectedNone: 'Aucun choix pour le moment',
      interestsSelectedOne: "1 centre d'intérêt choisi",
      interestsSelectedMany: "{count} centres d'intérêt choisis",
      interestsUnsaved: 'Modifications non enregistrées',
      interestsSave: 'Enregistrer mes choix',
      interestsSaving: 'Enregistrement…',
      interestsSaved: "Vos centres d'intérêt sont enregistrés.",
      interestsUnchanged: "Vos centres d'intérêt étaient déjà à jour.",
      interestsLoadError: "Vos centres d'intérêt ne sont pas accessibles pour le moment. Réessayez dans un instant.",
      interestsSaveError: "L'enregistrement n'a pas abouti. Réessayez dans un instant.",
      interestsRateLimited: "Un instant, s'il vous plaît\u00a0: réessayez dans une minute.",
      interestsRequired: "Choisissez au moins un centre d'intérêt.",
      interestsCatalogueChanged:
        "La liste des centres d'intérêt vient d'être mise à jour. Rechargez-la pour retrouver vos choix.",
      interestsReload: 'Recharger la liste',
      interestsRetry: 'Réessayer',
      interestsComingSoonTitle: 'Bientôt disponible',
      interestsComingSoonText:
        'Vous pourrez bientôt choisir ici ce que vous aimez, pour que le club vous convie aux moments qui vous ressemblent.',
      interestsContactTitle: 'Un petit détail à régler',
      interestsContactText:
        "Nous n'arrivons pas encore à relier votre compte à votre fiche de membre. Écrivez-nous, nous arrangerons cela rapidement\u00a0:",
    },
    thankYou: {
      title: 'Merci - Pavillon 46',
      description: 'Merci pour votre demande',
      heading: 'Merci pour votre demande',
      message1: 'Vous recevrez un e-mail de confirmation.',
      message2: 'Nous vous contacterons sous peu.',
      bookHeading: 'Et si nous nous rencontrions ?',
      bookBody: "Vous pouvez dès maintenant choisir le moment de votre rencontre avec l'équipe.",
      bookCta: 'Choisir le moment de ma rencontre',
      bookNote: "Votre lien personnel vous attend aussi dans l'e-mail de confirmation.",
    },
    booking: {
      title: 'Demandez une rencontre — Pavillon 46',
      description: "Demandez une rencontre avec l'équipe du Pavillon 46\u00a0: choisissez le jour et l'heure qui vous conviennent.",
      eyebrow: 'Rendez-vous privé',
      headingStart: 'Demandez une',
      headingAccent: 'rencontre',
      lede: "Choisissez un jour, puis l'heure qui vous convient. Notre équipe vous confirmera le rendez-vous par e-mail.",
      inviteGreeting: 'Bonjour {name}, nous serions ravis de vous rencontrer.',
      inviteInvalid: "Ce lien d'invitation n'est plus valable. Vous pouvez tout de même demander un rendez-vous ci-dessous.",
      durationLabel: 'Durée',
      durationValue: '{minutes} minutes',
      placeLabel: 'Lieu',
      placeValue: 'Pavillon 46 · La Croix-sur-Lutry · Vaud, Suisse',
      codeLabel: 'Votre code',
      timeZoneNote: 'Heures de Suisse',
      stepsLabel: 'Étapes de la demande',
      stepDay: 'Jour',
      stepTime: 'Heure',
      stepDetails: 'Coordonnées',
      chooseDay: 'Choisissez un jour',
      prevMonth: 'Mois précédent',
      nextMonth: 'Mois suivant',
      legendAvailable: 'Disponible',
      legendFull: 'Complet',
      legendClosed: 'Indisponible',
      dayAvailable: '{count} heures libres',
      dayAvailableOne: '1 heure libre',
      dayFull: 'complet',
      dayClosed: 'indisponible',
      today: "aujourd'hui",
      calendarHelp: 'Flèches pour changer de jour, Entrée pour le choisir.',
      chooseTime: 'Choisissez une heure',
      chooseDayFirst: 'Sélectionnez un jour pour voir les heures libres.',
      morning: 'Matin',
      afternoon: 'Après-midi',
      noSlots: 'Plus aucune heure libre ce jour-là. Choisissez un autre jour.',
      noAvailability: "Aucune date n'est ouverte pour le moment. Écrivez-nous à info@pavillon46.ch : nous trouverons un moment ensemble.",
      nextAvailable: 'Prochaine disponibilité',
      loading: 'Chargement des disponibilités…',
      loadError: 'Impossible de charger les disponibilités.',
      retry: 'Réessayer',
      yourDetails: 'Vos coordonnées',
      selectedSlot: 'Le moment souhaité',
      change: 'Modifier',
      firstName: 'Prénom',
      lastName: 'Nom',
      email: 'Adresse e-mail',
      phone: 'Téléphone',
      phoneHint: 'Pour vous joindre si besoin.',
      message: 'Message',
      optional: 'facultatif',
      messagePlaceholder: 'Une question, une précision ?',
      lockedHint: 'Repris de votre invitation.',
      sendRequest: 'Envoyer ma demande',
      sendingRequest: 'Envoi…',
      errFirstName: 'Indiquez votre prénom.',
      errLastName: 'Indiquez votre nom.',
      errEmail: 'Indiquez une adresse e-mail valide.',
      errPhone: 'Indiquez un numéro de téléphone valide.',
      errMessage: 'Votre message est trop long (1000 caractères au plus).',
      errPlace: 'Indiquez le lieu du rendez-vous.',
      errTaken: "Cette heure vient d'être prise. Choisissez-en une autre.",
      errTypeTaken: "Cette façon de nous rencontrer n'est plus possible à cette heure. Choisissez une autre heure.",
      errRateLimited: 'Trop de tentatives. Réessayez dans quelques minutes.',
      errGeneric: "Votre demande n'a pas abouti. Réessayez, ou écrivez-nous à info@pavillon46.ch.",
      doneEyebrow: 'Demande envoyée',
      doneHeading: 'Merci, {name}.',
      doneHeadingNoName: 'Merci.',
      doneBody: 'Votre demande de rendez-vous nous est bien parvenue. Notre équipe vous la confirmera par e-mail à {email}.',
      backHome: "Retour à l'accueil",
      contactLine: 'Un empêchement ? Écrivez-nous à',
      meetingTypeLegend: 'Comment souhaitez-vous nous rencontrer ?',
      meetingTypesLimited: "D'autres façons de nous rencontrer sont proposées à d'autres heures.",
      typeVideo: 'Appel vidéo',
      typeVideoHint: 'Nous vous envoyons le lien par e-mail',
      typeAddress: "À l'adresse de votre choix",
      typeAddressHint: 'Votre bureau, par exemple',
      typeHotel: 'Dans un hôtel',
      typeHotelHint: "L'hôtel de votre choix",
      typeInPerson: 'Au Pavillon 46',
      typeInPersonHint: 'En personne, à La Croix-sur-Lutry',
      typePhone: 'Appel téléphonique',
      typePhoneHint: 'Nous vous appelons',
      placeAddressLabel: 'Adresse du rendez-vous',
      placeAddressPlaceholder: 'Rue et numéro, localité',
      placeHotelLabel: "Nom de l'hôtel et ville",
      placeHotelPlaceholder: "Nom de l'hôtel, ville",
      formatLabel: 'Format',
      videoValue: 'Appel vidéo · le lien vous sera envoyé par e-mail avant le rendez-vous',
      phoneValue: 'Appel téléphonique · nous vous appellerons au {phone}',
      phoneHintCall: 'Nous vous appellerons à ce numéro.',
      lockedHintLink: 'Repris de votre lien de réservation.',
      linkInvalidOpen: "Ce lien de réservation n'est plus valable. Vous pouvez tout de même demander un rendez-vous ci-dessous.",
      waitlistLede: "Une rencontre avec l'équipe, pour les personnes inscrites sur notre liste d'attente.",
      waitlistEyebrow: "Liste d'attente",
      waitlistHeading: "Nos rencontres commencent par la liste d'attente",
      waitlistBody: "Pour préserver l'esprit du club, nous rencontrons d'abord les personnes inscrites sur notre liste d'attente. L'inscription ne prend que quelques minutes, et vous pourrez aussitôt nous proposer le moment de notre rencontre.",
      waitlistJoin: "Rejoindre la liste d'attente",
      waitlistAlready: "Déjà sur la liste d'attente ?",
      waitlistAlreadyBody: "Indiquez l'adresse e-mail de votre inscription, ou de votre compte membre\u00a0: nous vous enverrons votre lien personnel pour demander un rendez-vous.",
      waitlistSend: 'Recevoir mon lien',
      waitlistSending: 'Envoi…',
      waitlistSent: "Merci. Si cette adresse figure sur notre liste d'attente, votre lien de réservation arrive dans quelques instants. Pensez à regarder aussi dans vos courriers indésirables.",
      waitlistSendAgain: 'Utiliser une autre adresse',
      waitlistErrGeneric: "La demande n'a pas abouti. Réessayez dans un instant.",
      linkInvalid: "Ce lien de réservation n'est plus valable. Demandez-en un nouveau ci-dessous.",
    },
    privacy: {
      title: 'Politique de confidentialité - Pavillon 46',
      description: 'Politique de confidentialité de Pavillon 46',
      heading: 'Politique de confidentialité',
      lastUpdated: 'Dernière mise à jour:',
      intro: "Chez Pavillon 46, nous accordons une grande importance à la protection de vos données personnelles. Cette politique de confidentialité explique comment nous collectons, utilisons, stockons et protégeons vos informations.",
      section1Title: '1. Collecte des données',
      section1Content: "Nous collectons les informations que vous nous fournissez directement lorsque vous vous inscrivez sur notre liste d'attente, notamment votre nom, votre adresse e-mail, votre numéro de téléphone et votre code postal.",
      section2Title: '2. Utilisation des données',
      section2Content: "Vos données personnelles sont utilisées exclusivement pour gérer votre inscription sur notre liste d'attente, vous contacter concernant votre candidature et vous informer des actualités de Pavillon 46.",
      section3Title: '3. Protection des données',
      section3Content: "Nous mettons en œuvre des mesures de sécurité techniques et organisationnelles appropriées pour protéger vos données personnelles contre tout accès non autorisé, perte, destruction ou altération.",
      section4Title: '4. Partage des données',
      section4Content: "Nous ne vendons, ne louons ni ne partageons vos données personnelles avec des tiers, sauf si la loi l'exige ou si vous avez donné votre consentement explicite.",
      section5Title: '5. Vos droits',
      section5Content: "Conformément à la législation suisse et européenne sur la protection des données, vous avez le droit d'accéder, de rectifier, de supprimer ou de limiter le traitement de vos données personnelles. Vous pouvez également vous opposer au traitement de vos données ou demander leur portabilité.",
      section6Title: '6. Conservation des données',
      section6Content: 'Nous conservons vos données personnelles aussi longtemps que nécessaire pour les finalités pour lesquelles elles ont été collectées, ou conformément aux obligations légales applicables.',
      section7Title: '7. Cookies et mesure d’audience',
      section7Content: "Notre site peut utiliser des cookies ou le stockage local du navigateur pour des fonctions essentielles (par ex. mémoriser la langue). Nous n’intégrons pas Google Analytics ni de pixels publicitaires. Une mesure d’audience technique, hébergée sur nos propres serveurs, enregistre des statistiques agrégées (pages consultées, clics sur certains éléments, domaine du site d’origine). Les adresses IP sont traitées sous forme hachée ; les libellés de clics sont limités en taille et filtrés pour limiter les données personnelles accidentelles.",
      section8Title: '8. Modifications',
      section8Content: 'Nous nous réservons le droit de modifier cette politique de confidentialité à tout moment. Les modifications seront publiées sur cette page avec une date de mise à jour révisée.',
      section9Title: '9. Contact',
      section9Content: "Pour toute question concernant cette politique de confidentialité ou pour exercer vos droits, veuillez nous contacter à l'adresse suivante:",
      contactEmail: 'contact@pavillon46.ch',
      location: 'La Croix-sur-Lutry, Suisse',
    },
    legal: {
      title: 'Mentions légales - Pavillon 46',
      description: 'Mentions légales de Pavillon 46',
      heading: 'Mentions légales',
      lastUpdated: 'Dernière mise à jour:',
      section1Title: '1. Informations légales',
      section1Content: 'Le présent site web est la propriété de Pavillon 46, situé à La Croix-sur-Lutry, Suisse.',
      section2Title: '2. Éditeur du site',
      section2Content: 'Directeur de la publication: Pavillon 46',
      section3Title: '3. Hébergement',
      section3Content: 'Ce site est hébergé sur Azure Static Web Apps, une plateforme cloud de Microsoft Corporation.',
      section4Title: '4. Propriété intellectuelle',
      section4Content: "L'ensemble du contenu de ce site (textes, images, logos, graphismes, etc.) est la propriété exclusive de Pavillon 46 et est protégé par les lois suisses et internationales sur la propriété intellectuelle. Toute reproduction, distribution, modification ou utilisation non autorisée est strictement interdite.",
      section5Title: '5. Responsabilité',
      section5Content: "Pavillon 46 s'efforce de fournir des informations exactes et à jour sur ce site. Cependant, nous ne pouvons garantir l'exactitude, l'exhaustivité ou l'actualité des informations. L'utilisation de ce site se fait à vos propres risques.",
      section6Title: '6. Liens externes',
      section6Content: "Ce site peut contenir des liens vers des sites web externes. Pavillon 46 n'est pas responsable du contenu ou des pratiques de confidentialité de ces sites tiers.",
      section7Title: '7. Protection des données',
      section7Content: 'Le traitement de vos données personnelles est régi par notre Politique de confidentialité, disponible sur ce site.',
      section8Title: '8. Droit applicable',
      section8Content: 'Les présentes mentions légales sont régies par le droit suisse. Tout litige relatif à ce site sera soumis à la juridiction exclusive des tribunaux suisses.',
      section9Title: '9. Contact',
      section9Content: 'Pour toute question concernant ces mentions légales, veuillez nous contacter à:',
      contactEmail: 'contact@pavillon46.ch',
      location: 'La Croix-sur-Lutry, Suisse',
    },
    press: {
      title: 'Presse — Pavillon 46',
      description: 'Les articles consacrés au Pavillon 46.',
      eyebrow: 'Presse',
      heading: 'Ils parlent de nous',
      intro: 'Ce que la presse écrit sur le Pavillon 46.',
      listLabel: 'Parutions',
      readArticle: "Lire l'article",
      notOnline: 'Article non disponible en ligne',
      inFrench: 'En français',
      inEnglish: 'En anglais',
    },
  },
  en: {
    common: {
      legal: 'Legal',
      privacy: 'Privacy Notice',
      goBack: '← Go Back',
      haveCode: 'I have a code',
      alreadyMember: 'Already a member?',
      press: 'Press',
      featuredIn: 'As featured in',
      opensInNewTab: 'opens in a new tab',
      memberPortal: 'Members Portal',
      byInvitation: 'By invitation',
      backToLogin: 'Back to login',
      language: 'Language',
    },
    home: {
      title: 'Pavillon 46',
      description: 'Welcome to Pavillon 46 - Life in Full Color',
      openingDate: `Opening ${OPENING_YEAR}`,
      welcomeText: 'Welcome to',
      sloganPart1: 'Life in',
      sloganPart2: 'Full',
      sloganPart3: 'Color',
      joinButton: 'Join the Waitlist',
      footerText: 'Access is by invitation, with limited memberships.',
    },
    waitlist: {
      title: 'Join the Waitlist - Pavillon 46',
      description: 'Join the waitlist for Pavillon 46',
      heading: 'Something unique is coming',
      detailsStepDescription: "Let's get to know you.",
      verifyStepDescription: "Finally, let's verify your mobile number.",
      hearAboutLabel: 'How did you hear about Pavillon 46?',
      firstNameLabel: 'First name',
      lastNameLabel: 'Last name',
      emailLabel: 'Email address',
      postalCodeLabel: 'Postal code',
      postalCodeHint: 'No postal code where you live? Enter your city.',
      referralCodeLabel: 'Referral code',
      optionalTag: 'optional',
      referralToggle: 'I have a referral code',
      referralFromLink: 'Added from your invitation link.',
      hearAboutOtherLabel: 'Tell us more',
      phoneLabel: 'Mobile number',
      countryCodeLabel: 'Country code',
      codeLabel: 'Code from the text message',
      phoneHint: "We'll text you a code.",
      codeSentHint: 'Code sent to {number}. It usually arrives within seconds.',
      codeSentAnnouncement: 'Code sent. Enter the code from the text message.',
      phoneWillSendTo: "We'll text the code to {number} ({country}).",
      stepDetails: 'Details',
      stepSource: 'Source',
      stepPhone: 'Mobile',
      progressLabel: 'Sign-up progress',
      stepDone: 'completed',
      stepCounter: 'Step {current} of {total}',
      continueButton: 'Continue',
      backButton: 'Back',
      backToHome: 'Back to home',
      sendCodeButton: 'Send code',
      sendingCode: 'Sending code…',
      verifyCode: 'Confirm',
      verifying: 'Checking…',
      submitting: 'Joining…',
      submitSuccess: 'Request sent',
      retrySubmit: 'Try again',
      resendCode: 'Resend code',
      resendIn: '(in {seconds}s)',
      changeNumber: 'Change number',
      codeResent: "We've sent you a new code.",
      resendAvailable: 'You can now request a new code.',
      phoneVerifiedRetry: "Your number is verified. All that's left is to send your request.",
      firstNameRequired: 'Enter your first name.',
      lastNameRequired: 'Enter your last name.',
      emailRequired: 'Enter your email address.',
      emailInvalid: 'This email address looks incomplete (e.g. name@example.com).',
      postalCodeRequired: 'Enter your postal code.',
      postalCodeInvalid: "This postal code doesn't look right.",
      hearAboutValidationSelect: 'Please choose an answer to continue.',
      phoneRequired: 'Enter your mobile number.',
      phoneInvalid: "This number doesn't look right. Please check the country code and the number.",
      codeRequired: 'Enter the code from the text message.',
      codeIncomplete: 'Enter the full code from the text message.',
      invalidCode: "That code doesn't match. Check the text message and try again.",
      codeExpired: 'This code has expired. Request a new one below.',
      codeTooManyAttempts: 'Too many attempts for this code. Request a new one below.',
      rateLimited: 'Too many attempts. Please wait a few minutes, then try again.',
      verifyUnavailable: 'Verification is temporarily unavailable. Please try again in a moment.',
      verifyError: "We couldn't send the text. Check the number, then try again in a few minutes.",
      errorMessage: "We couldn't send your request. Please try again in a moment.",
      serverError: "We couldn't reach the server. Check your internet connection, then try again.",
      hearAboutOptions: {
        social: 'Social media',
        friends: 'Friends and family',
        press: 'Press',
        other: 'Other',
      },
    },
    login: {
      title: 'Member Login — Pavillon 46',
      description: 'Sign in to the Pavillon 46 Members Portal',
      heading: 'Member Login',
      subtitle: 'Sign in to access your private Members Portal.',
      logoAlt: 'PAVILLON 46',
      accountPlaceholder: 'Email address',
      passwordPlaceholder: 'Password',
      submitButton: 'Sign in',
      loading: 'Signing in…',
      showPassword: 'Show',
      hidePassword: 'Hide',
      validationError: 'Please enter your email address and your password.',
      successMessage: 'The private portal is being finalized. Your access will be enabled very soon.',
      joinWaitlistLink: 'Not a member yet? Join the waitlist',
      failed: 'Incorrect email address or password.',
      inactive: 'This account is not active. Please contact Pavillon 46.',
      unavailable: 'We could not sign you in just now. Please try again in a moment.',
      forgotPasswordLink: 'Forgot password?',
      forgotTitle: 'Forgot password — Pavillon 46',
      forgotDescription: 'Reset your Pavillon 46 password.',
      forgotHeading: 'Forgot password',
      forgotSubtitle: "Enter your email and we'll send you a reset link.",
      forgotEmailPlaceholder: 'Your email address',
      forgotSubmit: 'Send the link',
      forgotSending: 'Sending…',
      forgotSent: "If an account exists with that email, we've sent you a link.",
      forgotRateLimited: 'Too many attempts. Please try again in a few minutes.',
      forgotFailed: 'Something went wrong. Please try again.',
      forgotInvalidEmail: 'Please enter a valid email address.',
    },
    dashboard: {
      navOverview: 'Overview',
      navReferral: 'Refer someone',
      navReferrals: 'My referrals',
      navProfile: 'Profile',
      navEvents: 'News',
      signOut: 'Sign out',
      pageTitle: '{page} — Pavillon 46',
      greeting: 'Welcome back,',
      memberLabel: 'Founding Member',
      loading: 'Loading…',
      loadError: 'Could not load data. Please try again.',
      copy: 'Copy',
      copied: 'Copied',
      copyLink: 'Copy link',
      linkCopied: 'Link copied',
      inviteWaysTitle: 'Two ways to invite',
      inviteWaysSub: 'Refer someone directly with their details, or share your personal code.',
      inviteWaysEyebrow: 'Invite',
      methodForm: 'With their details',
      methodCode: 'With your code',
      welcomeHeading: 'Welcome to Pavillon 46,',
      welcomeSub: 'Your private Members Portal. Refer someone you trust.',
      setPwTitle: 'Set your password',
      setPwSubtitle: 'For your security, choose a new password before continuing.',
      newPassword: 'New password',
      confirmPassword: 'Confirm password',
      setPwSubmit: 'Save and continue',
      setPwSaving: 'Saving…',
      setPwMismatch: 'The passwords do not match.',
      setPwTooShort: 'Password must be at least 8 characters.',
      resetPwEyebrow: 'Password reset',
      resetPwTitle: 'New password',
      resetPwSubtitle: 'Choose a new password for your account.',
      resetPwSubmit: 'Save password',
      resetPwSaving: 'Saving…',
      resetPwSuccess: 'Your password has been updated. You can now sign in.',
      resetPwGoToLogin: 'Sign in',
      resetPwInvalidToken: 'This link is invalid or has expired. Please request a new one.',
      resetPwMissingToken: 'This reset link is incomplete.',
      resetPwRateLimited: 'Too many attempts. Please try again later.',
      resetPwFailed: 'Could not save the password. Please try again.',
      resetPwPageTitle: 'Reset password — Pavillon 46',
      resetPwPageDescription: 'Choose a new password for your Pavillon 46 account.',
      welcomePwEyebrow: 'Welcome',
      welcomePwTitle: 'Welcome to Pavillon 46',
      welcomePwSubtitle: 'Choose your password to open your Members Portal.',
      welcomePwSubmit: 'Set this password',
      welcomePwSuccess: 'Your password is set. Welcome! You can now sign in.',
      welcomePwInvalidToken: 'This welcome link has expired or was already used. Request a new one with “Forgot password”.',
      welcomePwPageTitle: 'Welcome — Pavillon 46',
      overviewTitle: 'Your Members Portal',
      overviewSubtitle: 'Welcome to the private circle of Pavillon 46.',
      statReferrals: 'Referrals',
      statAccepted: 'Accepted',
      statBonus: 'Free months',
      yourCode: 'Your referral code',
      referralCardTitle: 'Refer someone you trust',
      referralCardText: 'Access to Pavillon 46 is by invitation. Refer someone — when they sign their contract, you each get a month free.',
      referralCardButton: 'Refer now',
      openingTitle: `Opening ${OPENING_YEAR}`,
      openingText: `Pavillon 46 will open in ${OPENING_YEAR} in La Croix-sur-Lutry. Members enjoy priority access.`,
      referralTitle: 'Refer a Founding Member',
      referralSubtitle: 'Recommend someone you trust: our team will get in touch with them.',
      fldFirstName: 'First name',
      fldLastName: 'Last name',
      fldEmail: 'Email address',
      fldPhone: 'Phone number',
      fldCity: 'City',
      fldMessage: 'Message (optional)',
      fldTheirLanguage: 'Their language',
      fldTheirLanguageHint: 'We will write to them in this language.',
      submit: 'Send referral',
      submitting: 'Sending…',
      errRequiredName: 'Please enter their first and last name.',
      errRequiredContact: 'Please enter at least an email address or a phone number.',
      errInvalidEmail: 'That email address does not look right.',
      errAlreadyReferred: 'You have already referred this person.',
      errReferralRateLimited: 'You have sent many referrals today. Please try again tomorrow.',
      errReferralFailed: 'The referral could not be sent. Please try again.',
      successTitle: 'Referral recorded',
      successText: 'Your recommendation has been submitted. Here is your referral code.',
      codeLabel: 'Referral code',
      applicationLabel: 'Application reference',
      shareLabel: 'Share link',
      referAnother: 'Refer another person',
      referSuccessTitle: 'Referral sent',
      referSuccessBody: 'You have successfully referred {name}. We will contact them shortly.',
      rewardTitle: 'A month on us — for both of you',
      rewardText: 'When the person you refer signs their membership contract, you and your guest each receive one month free.',
      rewardEyebrow: 'Referral reward',
      rewardYou: 'You',
      rewardGuest: 'Your guest',
      rewardMonthFree: '1 month free',
      referralsTitle: 'My referrals',
      referralsSubtitle: 'Track the applications of the people you referred.',
      referralsEmpty: 'You have not referred anyone yet.',
      colName: 'Name',
      colContact: 'Contact',
      colDate: 'Date',
      colStatus: 'Status',
      statusPending: 'Pending',
      statusReviewing: 'Under review',
      statusAccepted: 'Accepted',
      statusDeclined: 'Not retained',
      totalLabel: 'Total',
      acceptedLabel: 'Accepted',
      bonusLabel: 'Free months',
      viewAll: 'View all',
      profileTitle: 'My profile',
      profileSubtitle: 'Manage your personal information.',
      fldCountry: 'Country',
      fldLanguage: 'Preferred language',
      emailReadonly: 'Your email address cannot be changed here. To update it, please contact Pavillon 46.',
      save: 'Save',
      saving: 'Saving…',
      saved: 'Changes saved',
      profileSaveError: 'Your changes could not be saved. Please try again.',
      eventsTitle: 'News & events',
      eventsSubtitle: 'Members-only updates from Pavillon 46.',
      eventsEmpty: 'No news at the moment.',
      navNewsletters: 'Newsletters',
      newslettersEyebrow: 'Stories',
      newslettersTitle: 'Our newsletters',
      newslettersSubtitle: 'Short pieces shared with members.',
      newslettersEmptyTitle: 'Nothing to read yet',
      newslettersEmptyHint: 'The next one will arrive soon.',
      newslettersReadMore: 'Read',
      newslettersPrefLabel: 'Newsletters by email',
      newslettersSubscribed: 'You receive our newsletters by email.',
      newslettersUnsubscribe: 'Unsubscribe',
      newslettersUnsubscribed: 'You no longer receive our newsletters by email.',
      newslettersResubscribe: 'Resubscribe',
      newslettersDatePrefix: 'Published on',
      newslettersOptOutSuccess: 'Unsubscribed successfully.',
      newslettersOptInSuccess: 'You are subscribed again.',
      newslettersOptOutError: 'Unsubscribing failed. Please try again.',
      newslettersOptInError: 'Resubscribing failed. Please try again.',
      newslettersBack: 'Back',
      newsletterAiRateLimited: 'Too many drafts generated. Please try again in a few minutes.',
      newsletterAiUnusable: 'The AI could not produce a usable draft. Try rephrasing your brief.',
      newsletterAiFailed: 'Generation failed. Please try again.',
      newsletterAiOverwriteConfirm: "Replace the content you've already written?",
      newsletterDeleteConfirm: 'Confirm delete?',
      newsletterDeleteFailed: 'Could not delete.',
      newsletterTestEmailsInvalid: 'No valid address detected.',
      newsletterSendAllFailed: 'All sends failed. Check the send log.',
      newsletterAudienceUnknown: 'Recipient count unavailable.',
      newsletterPanelDraftingTitle: 'Assisted drafting',
      newsletterPanelMetadataTitle: 'Metadata',
      newsletterPanelFrenchTitle: 'French copy',
      newsletterPanelEnglishTitle: 'English copy',
      newsletterPanelPreviewTitle: 'Preview',
      newsletterPanelActionsTitle: 'Actions',
      newsletterFieldTag: 'Tag',
      newsletterFieldImageKeyword: 'Image keyword',
      newsletterFieldCoverUrl: 'Cover image URL',
      newsletterFieldTitleFr: 'Title (French)',
      newsletterFieldTitleEn: 'Title (English)',
      newsletterFieldBodyFr: 'Body (French)',
      newsletterFieldBodyEn: 'Body (English)',
      newsletterRequiredMark: '*',
      newsletterFieldRequired: 'Required before publishing.',
      newsletterUnsavedTitle: 'Leave without saving?',
      newsletterUnsavedBody:
        'The changes to this newsletter have not been saved yet. They will be lost if you leave now.',
      newsletterUnsavedStay: 'Stay on this page',
      newsletterUnsavedLeave: 'Leave without saving',
      newsletterSendNeedsPublish:
        'Publish this newsletter before sending it — only a published newsletter can go out to members.',
      newsletterSendNeedsSave:
        'Save your changes before sending — the newsletter goes out exactly as stored, not as shown here.',
      newsletterSentReadOnly:
        'This newsletter has been sent. Its content is locked so it still matches what members received.',
      newsletterSave: 'Save',
      newsletterSaving: 'Saving…',
      newsletterSaved: 'Saved',
      newsletterCancel: 'Cancel',
      newsletterDelete: 'Delete',
      newsletterDeleting: 'Deleting…',
      newsletterPublish: 'Publish',
      newsletterUnpublish: 'Unpublish',
      newsletterPublishing: 'Publishing…',
      newsletterColDate: 'Date',
      newsletterColTitle: 'Title',
      newsletterColTag: 'Tag',
      newsletterColStatus: 'Status',
      newsletterColRecipients: 'Recipients',
      newsletterColLastSent: 'Last sent',
      newsletterRecipientsFigureLabel: '{sent} of {total} recipients reached',
      newsletterFilterAll: 'All statuses',
      newsletterFilterDraft: 'Drafts',
      newsletterFilterPublished: 'Published',
      newsletterFilterSent: 'Sent',
      newsletterKpiDrafts: 'Drafts',
      newsletterKpiDraftsSub: 'being written',
      newsletterKpiPublished: 'Published',
      newsletterKpiPublishedSub: 'ready to send',
      newsletterKpiSent: 'Sent',
      newsletterKpiSentSub: 'out to members',
      newsletterCoverNone: 'No cover chosen.',
      newsletterCoverSearchHint:
        'Search Unsplash for “{keyword}”, then paste the image URL above.',
      newsletterCoverFailed: 'This URL does not load. Check it, or choose another image.',
      newsletterCoverCredit: 'Photo: {name}',
      newsletterStatusDraft: 'Draft',
      newsletterStatusPublished: 'Published',
      newsletterStatusSent: 'Sent',
      newsletterUntitled: '(untitled)',
      newsletterKicker: 'Editorial',
      newsletterClose: 'Close',
      newsletterBusy: 'Loading…',
      newsletterListEmptyTitle: 'No newsletters yet',
      newsletterListEmptyBody: 'Write the first piece your members will receive.',
      newsletterListEmptyCta: 'New newsletter',
      newsletterListLoading: 'Loading newsletters…',
      newsletterListRetry: 'Try again',
      newsletterSendModalTitle: 'Send to members',
      newsletterSendSummary: 'Subject: “{subject}” — sent from {sender}.',
      newsletterSendRecipientCount:
        '{count} active, subscribed members will receive this newsletter.',
      newsletterSendRecipientCountOne:
        'One active, subscribed member will receive this newsletter.',
      newsletterSendTestLabel: 'Test send',
      newsletterSendTestHint:
        'One or more addresses, separated by commas. Only these addresses receive the newsletter; the status and history stay unchanged.',
      newsletterSendTestAction: 'Send test ({count})',
      newsletterSendAllAction: 'Send to all members',
      newsletterSendTypedConfirm:
        'Type the newsletter title exactly to confirm the send: {title}',
      newsletterSendOutcomeAllSent: 'Newsletter delivered to {count} members.',
      newsletterSendOutcomePartial: '{sent} delivered, {failed} failed.',
      newsletterSendOutcomeAllFailed: 'No send went through.',
      newsletterSendFailedListHint: 'The addresses concerned are listed below.',
      newsletterSendResendFailed: 'Resend to the {count} that failed',
      newsletterSendIrreversible: 'A send cannot be undone — the messages leave immediately.',
      newslettersRetry: 'Try again',
      newslettersListLabel: 'Newsletter list',
      newslettersPublishedOn: 'Published on {date}',
      navInterests: 'My interests',
      interestsEyebrow: 'What you enjoy',
      interestsTitle: 'My interests',
      interestsWhy:
        'The club uses them to invite you to what you enjoy, and to bring together members who share the same passions.',
      interestsHint: 'Choose as many as you like; you can change them at any time.',
      interestsOtherFamily: 'Other',
      interestsSelectedNone: 'Nothing chosen yet',
      interestsSelectedOne: '1 interest chosen',
      interestsSelectedMany: '{count} interests chosen',
      interestsUnsaved: 'Unsaved changes',
      interestsSave: 'Save my choices',
      interestsSaving: 'Saving…',
      interestsSaved: 'Your interests have been saved.',
      interestsUnchanged: 'Your interests were already up to date.',
      interestsLoadError: "Your interests can't be reached right now. Please try again in a moment.",
      interestsSaveError: 'Your choices could not be saved. Please try again in a moment.',
      interestsRateLimited: 'Just a moment, please: try again in a minute.',
      interestsRequired: 'Please choose at least one interest.',
      interestsCatalogueChanged: 'The list of interests has just been updated. Reload it to see your choices again.',
      interestsReload: 'Reload the list',
      interestsRetry: 'Try again',
      interestsComingSoonTitle: 'Coming soon',
      interestsComingSoonText:
        'You will soon be able to tell us here what you enjoy, so the club can invite you to the moments that suit you.',
      interestsContactTitle: 'One small thing to sort out',
      interestsContactText:
        "We can't link your account to your membership record just yet. Write to us and we'll sort it out quickly:",
    },
    thankYou: {
      title: 'Thank You - Pavillon 46',
      description: 'Thank you for your inquiry',
      heading: 'Thank you for your inquiry',
      message1: "You'll receive a confirmation email.",
      message2: 'We will contact you shortly.',
      bookHeading: 'Shall we meet?',
      bookBody: 'You can already choose a time to meet the team.',
      bookCta: 'Choose a time for your meeting',
      bookNote: 'Your personal link is also in your confirmation email.',
    },
    booking: {
      title: 'Request a meeting — Pavillon 46',
      description: 'Request a meeting with the Pavillon 46 team: choose the day and time that suit you.',
      eyebrow: 'Private meeting',
      headingStart: 'Request a',
      headingAccent: 'meeting',
      lede: 'Pick a day, then the time that suits you. Our team will confirm the meeting by email.',
      inviteGreeting: 'Hello {name}, we would be delighted to meet you.',
      inviteInvalid: 'This invitation link is no longer valid. You can still request a meeting below.',
      durationLabel: 'Duration',
      durationValue: '{minutes} minutes',
      placeLabel: 'Place',
      placeValue: 'Pavillon 46 · La Croix-sur-Lutry · Vaud, Switzerland',
      codeLabel: 'Your code',
      timeZoneNote: 'Swiss time',
      stepsLabel: 'Steps of your request',
      stepDay: 'Day',
      stepTime: 'Time',
      stepDetails: 'Details',
      chooseDay: 'Choose a day',
      prevMonth: 'Previous month',
      nextMonth: 'Next month',
      legendAvailable: 'Available',
      legendFull: 'Full',
      legendClosed: 'Unavailable',
      dayAvailable: '{count} times available',
      dayAvailableOne: '1 time available',
      dayFull: 'full',
      dayClosed: 'unavailable',
      today: 'today',
      calendarHelp: 'Arrow keys move between days, Enter chooses one.',
      chooseTime: 'Choose a time',
      chooseDayFirst: 'Select a day to see the free times.',
      morning: 'Morning',
      afternoon: 'Afternoon',
      noSlots: 'No time left that day. Please pick another day.',
      noAvailability: 'No dates are open right now. Write to us at info@pavillon46.ch and we will find a time together.',
      nextAvailable: 'Next available',
      loading: 'Loading availability…',
      loadError: "We couldn't load the availability.",
      retry: 'Try again',
      yourDetails: 'Your details',
      selectedSlot: 'Your requested time',
      change: 'Change',
      firstName: 'First name',
      lastName: 'Last name',
      email: 'Email address',
      phone: 'Phone',
      phoneHint: 'So we can reach you if needed.',
      message: 'Message',
      optional: 'optional',
      messagePlaceholder: 'A question, anything we should know?',
      lockedHint: 'From your invitation.',
      sendRequest: 'Send my request',
      sendingRequest: 'Sending…',
      errFirstName: 'Please enter your first name.',
      errLastName: 'Please enter your last name.',
      errEmail: 'Please enter a valid email address.',
      errPhone: 'Please enter a valid phone number.',
      errMessage: 'Your message is too long (1,000 characters at most).',
      errPlace: 'Tell us where you would like to meet.',
      errTaken: 'This time was just taken. Please pick another.',
      errTypeTaken: 'This way to meet is no longer possible at this time. Please pick another time.',
      errRateLimited: 'Too many attempts. Please try again in a few minutes.',
      errGeneric: "Your request didn't go through. Please try again, or write to us at info@pavillon46.ch.",
      doneEyebrow: 'Request sent',
      doneHeading: 'Thank you, {name}.',
      doneHeadingNoName: 'Thank you.',
      doneBody: 'We have received your meeting request. Our team will confirm it by email at {email}.',
      backHome: 'Back to the home page',
      contactLine: 'Something came up? Write to us at',
      meetingTypeLegend: 'How would you like to meet?',
      meetingTypesLimited: 'Other ways to meet are offered at other times.',
      typeVideo: 'Video call',
      typeVideoHint: 'We email you the link',
      typeAddress: 'At an address of your choice',
      typeAddressHint: 'Your office, for example',
      typeHotel: 'At a hotel',
      typeHotelHint: 'The hotel of your choice',
      typeInPerson: 'At Pavillon 46',
      typeInPersonHint: 'In person, at La Croix-sur-Lutry',
      typePhone: 'Phone call',
      typePhoneHint: 'We call you',
      placeAddressLabel: 'Address for the meeting',
      placeAddressPlaceholder: 'Street and number, town',
      placeHotelLabel: 'Hotel name and town',
      placeHotelPlaceholder: 'Hotel name, town',
      formatLabel: 'Format',
      videoValue: 'Video call · we will email you the link before the meeting',
      phoneValue: 'Phone call · we will call you on {phone}',
      phoneHintCall: 'We will call you on this number.',
      lockedHintLink: 'From your booking link.',
      linkInvalidOpen: 'This booking link is no longer valid. You can still request a meeting below.',
      waitlistLede: 'A meeting with the team, for the people on our waitlist.',
      waitlistEyebrow: 'Waitlist',
      waitlistHeading: 'Our meetings begin with the waitlist',
      waitlistBody: 'To keep the spirit of the club, we first meet the people on our waitlist. Joining takes only a few minutes, and you can then request a time to meet us straight away.',
      waitlistJoin: 'Join the waitlist',
      waitlistAlready: 'Already on the waitlist?',
      waitlistAlreadyBody: "Enter the email address you joined with, or your member account's, and we will send you your personal link to request a meeting.",
      waitlistSend: 'Get my booking link',
      waitlistSending: 'Sending…',
      waitlistSent: 'Thank you. If this address is on our waitlist, your booking link is on its way. Do check your spam folder too.',
      waitlistSendAgain: 'Use another address',
      waitlistErrGeneric: "That didn't go through. Please try again in a moment.",
      linkInvalid: 'This booking link is no longer valid. Ask for a new one below.',
    },
    privacy: {
      title: 'Privacy Policy - Pavillon 46',
      description: 'Pavillon 46 Privacy Policy',
      heading: 'Privacy Policy',
      lastUpdated: 'Last updated:',
      intro: 'At Pavillon 46, we take the protection of your personal data very seriously. This privacy policy explains how we collect, use, store, and protect your information.',
      section1Title: '1. Data Collection',
      section1Content: 'We collect information that you provide directly to us when you join our waitlist, including your name, email address, phone number, and postal code.',
      section2Title: '2. Data Usage',
      section2Content: 'Your personal data is used exclusively to manage your waitlist registration, contact you regarding your application, and inform you about Pavillon 46 news.',
      section3Title: '3. Data Protection',
      section3Content: 'We implement appropriate technical and organizational security measures to protect your personal data against unauthorized access, loss, destruction, or alteration.',
      section4Title: '4. Data Sharing',
      section4Content: 'We do not sell, rent, or share your personal data with third parties, except as required by law or with your explicit consent.',
      section5Title: '5. Your Rights',
      section5Content: 'In accordance with Swiss and European data protection legislation, you have the right to access, rectify, delete, or limit the processing of your personal data. You may also object to the processing of your data or request its portability.',
      section6Title: '6. Data Retention',
      section6Content: 'We retain your personal data for as long as necessary for the purposes for which it was collected, or in accordance with applicable legal obligations.',
      section7Title: '7. Cookies and usage measurement',
      section7Content: 'Our site may use cookies or browser local storage for essential features (for example, remembering your language). We do not embed Google Analytics or advertising pixels. We run first-party, server-hosted usage measurement that records aggregated statistics (pages viewed, clicks on certain controls, referring site domain). IP addresses are stored only in hashed form; click labels are length-limited and scrubbed to reduce accidental personal data.',
      section8Title: '8. Modifications',
      section8Content: 'We reserve the right to modify this privacy policy at any time. Changes will be published on this page with a revised update date.',
      section9Title: '9. Contact',
      section9Content: 'For any questions regarding this privacy policy or to exercise your rights, please contact us at:',
      contactEmail: 'contact@pavillon46.ch',
      location: 'La Croix-sur-Lutry, Switzerland',
    },
    legal: {
      title: 'Legal Notice - Pavillon 46',
      description: 'Pavillon 46 Legal Notice',
      heading: 'Legal Notice',
      lastUpdated: 'Last updated:',
      section1Title: '1. Legal Information',
      section1Content: 'This website is the property of Pavillon 46, located in La Croix-sur-Lutry, Switzerland.',
      section2Title: '2. Website Publisher',
      section2Content: 'Publisher: Pavillon 46',
      section3Title: '3. Hosting',
      section3Content: 'This site is hosted on Azure Static Web Apps, a cloud platform by Microsoft Corporation.',
      section4Title: '4. Intellectual Property',
      section4Content: 'All content on this site (texts, images, logos, graphics, etc.) is the exclusive property of Pavillon 46 and is protected by Swiss and international intellectual property laws. Any unauthorized reproduction, distribution, modification, or use is strictly prohibited.',
      section5Title: '5. Liability',
      section5Content: 'Pavillon 46 strives to provide accurate and up-to-date information on this site. However, we cannot guarantee the accuracy, completeness, or timeliness of the information. Use of this site is at your own risk.',
      section6Title: '6. External Links',
      section6Content: 'This site may contain links to external websites. Pavillon 46 is not responsible for the content or privacy practices of these third-party sites.',
      section7Title: '7. Data Protection',
      section7Content: 'The processing of your personal data is governed by our Privacy Policy, available on this site.',
      section8Title: '8. Applicable Law',
      section8Content: 'These legal notices are governed by Swiss law. Any dispute relating to this site shall be subject to the exclusive jurisdiction of Swiss courts.',
      section9Title: '9. Contact',
      section9Content: 'For any questions regarding these legal notices, please contact us at:',
      contactEmail: 'contact@pavillon46.ch',
      location: 'La Croix-sur-Lutry, Switzerland',
    },
    press: {
      title: 'Press — Pavillon 46',
      description: 'Articles about Pavillon 46.',
      eyebrow: 'Press',
      heading: 'As featured in',
      intro: 'What the press has written about Pavillon 46.',
      listLabel: 'Publications',
      readArticle: 'Read the article',
      notOnline: 'Article not available online',
      inFrench: 'In French',
      inEnglish: 'In English',
    },
  },
}

export function useTranslations<K extends keyof Translations>(
  language: Language,
  section: K,
): Translations[K] {
  return (translations[language] ?? translations.fr)[section]
}
