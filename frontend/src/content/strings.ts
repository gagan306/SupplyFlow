const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'] as const;
const MONTHS = [
  'Jan',
  'Feb',
  'Mar',
  'Apr',
  'May',
  'Jun',
  'Jul',
  'Aug',
  'Sep',
  'Oct',
  'Nov',
  'Dec',
] as const;

export function formatShortDate(value: string | Date): string {
  const date = value instanceof Date ? value : new Date(value);
  if (Number.isNaN(date.getTime())) return 'Date not set';
  const dayName = WEEKDAYS[date.getDay()];
  const dayNum = date.getDate();
  const monthName = MONTHS[date.getMonth()];
  return `${dayName} ${dayNum} ${monthName}`;
}

export function formatDueDate(value: string | Date): string {
  return `Due ${formatShortDate(value)}`;
}

export function formatDaysLate(dueValue: string | Date, now: Date = new Date()): string | null {
  const due = dueValue instanceof Date ? dueValue : new Date(dueValue);
  if (Number.isNaN(due.getTime())) return null;
  const diffMs = now.getTime() - due.getTime();
  if (diffMs <= 0) return null;
  const days = Math.max(1, Math.floor(diffMs / (1000 * 60 * 60 * 24)));
  return days === 1 ? '1 day late' : `${days} days late`;
}

const irregularPlurals: Record<string, string> = {
  box: 'boxes',
  ream: 'reams',
  piece: 'pieces',
  sheet: 'sheets',
  bottle: 'bottles',
  pack: 'packs',
  cartridge: 'cartridges',
  pair: 'pairs',
  item: 'items',
  day: 'days',
};

export function formatQuantityWithUnit(quantity: number, singularUnit: string): string {
  const cleanUnit = singularUnit.trim().toLowerCase() || 'item';
  if (Math.abs(quantity) === 1) {
    return `${quantity} ${cleanUnit}`;
  }
  const plural = irregularPlurals[cleanUnit] ?? `${cleanUnit}s`;
  return `${quantity} ${plural}`;
}

export const enumLabels = {
  assetStatus: {
    Available: 'Available',
    CheckedOut: 'Borrowed',
    InTransit: 'On the way',
    Maintenance: 'Being repaired',
    Lost: 'Lost',
    Retired: 'No longer in use',
  } as Record<string, string>,

  condition: {
    New: 'New',
    Good: 'Good',
    Fair: 'Worn',
    Poor: 'Worn',
    Damaged: 'Damaged',
  } as Record<string, string>,

  movementType: {
    Receive: 'Items received',
    Issue: 'Given out',
    TransferOut: 'Sent to branch',
    TransferIn: 'Arrived from branch',
    Adjust: 'Count adjusted',
  } as Record<string, string>,

  requestStatus: {
    Draft: 'Draft',
    Submitted: 'Waiting for approval',
    Approved: 'Approved',
    PartiallyApproved: 'Partly approved',
    Rejected: 'Rejected',
    Escalated: 'Sent to office above',
    Dispatched: 'On the way',
    Received: 'Delivered',
    Closed: 'Delivered',
    Cancelled: 'Cancelled',
  } as Record<string, string>,

  priority: {
    Low: 'Low',
    Normal: 'Normal',
    High: 'High',
    Urgent: 'Urgent',
  } as Record<string, string>,

  loanStatus: {
    Open: 'Borrowed',
    Overdue: 'Late',
    Returned: 'Taken back',
    Lost: 'Lost',
  } as Record<string, string>,

  unitType: {
    HeadOffice: 'Head office',
    Region: 'Region',
    Branch: 'Branch',
    Department: 'Department',
  } as Record<string, string>,

  locationType: {
    CentralStore: 'Central store room',
    BranchStore: 'Branch store room',
    Office: 'Office',
    Lab: 'Equipment room',
    Warehouse: 'Warehouse',
  } as Record<string, string>,

  itemKind: {
    Consumable: 'Used-up item',
    Reusable: 'Item you take back',
  } as Record<string, string>,

  barcodeTargetType: {
    Item: 'Supply item',
    Asset: 'Item you take back',
    User: 'Staff card',
    Location: 'Store room or place',
  } as Record<string, string>,

  symbology: {
    QR: 'QR code',
    Code128: 'Barcode',
  } as Record<string, string>,

  auditAction: {
    'Auth.LoginSucceeded': 'Signed in',
    'Auth.LoginFailed': 'Sign-in did not match',
    'Auth.Logout': 'Signed out',
    'Organization.Seeded': 'Organization set up',
    'Organization.Created': 'Added organization',
    'OrgUnit.Created': 'Added branch or department',
    'Loan.CheckedOut': 'Gave out item',
    'SupplyRequest.Submitted': 'Sent request for items',
    'SupplyRequest.Approved': 'Approved request',
    'SupplyRequest.Partial': 'Partly approved request',
    'SupplyRequest.Rejected': 'Rejected request',
    'SupplyRequest.Escalated': 'Sent request to office above',
  } as Record<string, string>,
} as const;

export function mapLabel(map: Record<string, string>, key: string | null | undefined, fallback = 'Other'): string {
  if (!key) return fallback;
  return map[key] ?? key;
}

export const strings = {
  app: {
    brandName: 'SupplyFlow',
    openingWorkspace: 'Opening your workspace...',
    loadingPage: 'Loading page...',
    activeOrgLabel: 'Your organization',
    allOrgsLabel: 'All organizations',
    noBranchSelected: 'No branch selected',
    signOut: 'Sign out',
    openMenu: 'Open menu',
    closeMenu: 'Close menu',
  },

  nav: {
    home: { label: 'Home', description: 'What needs your attention today' },
    organization: { label: 'Branches and store rooms', description: 'Branches, departments, and store rooms' },
    catalog: { label: 'Items and suppliers', description: 'Things we stock and where we buy them' },
    barcode: { label: 'Scan and labels', description: 'Scan labels and look up tag numbers' },
    stock: { label: 'Quantity in stock', description: 'Quantities in each store room and stock history' },
    assets: { label: 'Items you take back', description: 'Equipment tracked one by one' },
    loans: { label: 'Borrowed items', description: 'Who has borrowed equipment and when it is due' },
    requests: { label: 'Requests for items', description: 'Ask for supplies or approve branch requests' },
    notifications: { label: 'Alerts and messages', description: 'Updates and messages from your team' },
    audit: { label: 'Activity history', description: 'Record of actions taken in the system' },
  },

  common: {
    loading: 'Loading...',
    genericError: 'Could not finish that action. Try again, or ask your manager if it keeps happening.',
    comingSoon: 'Coming soon',
    openAction: 'View details',
    saving: 'Saving...',
    unknownItem: 'Supply item',
    unknownStore: 'Store room',
    unknownBranch: 'Branch',
    staffMemberFallback: 'Staff member',
    youLabel: 'You',
    noneDash: '—',
    add: 'Add',
    edit: 'Edit',
    delete: 'Delete',
    save: 'Save changes',
    cancel: 'Cancel',
    deleting: 'Deleting...',
    actions: 'Actions',
    searchPlaceholder: 'Search...',
    active: 'Active',
    inactive: 'Paused',
    confirmDeleteTitle: 'Delete this record?',
    confirmDeleteMessage: 'This removes the record from active lists. History that references it is kept.',
    keepIt: 'Keep it',
    refresh: 'Refresh',
    showInactive: 'Show paused',
    noPermission: 'Your role cannot change this section.',
  },

  auth: {
    heroTitle: 'SupplyFlow',
    heroSubtitle: 'Track office supplies, scan equipment in and out, and request items across branches.',
    signInTitle: 'Sign in',
    signInHelp: 'Enter your work email and password to start.',
    emailLabel: 'Work email',
    emailPlaceholder: 'you@organization.local',
    passwordLabel: 'Password',
    signInButton: 'Sign in',
    signingInButton: 'Signing in...',
    signInFailed: 'Your email or password did not match. Check both and try again.',
    devQuickLoginTitle: 'Quick sign-in for testing',
    devPasswordNote: 'Test password: SupplyFlow!2026',
    devAccountLabels: {
      PlatformAdmin: { title: 'System setup', hint: 'Add organizations' },
      OrganizationAdmin: { title: 'Organization setup', hint: 'Branches, people, and items' },
      UnitManager: { title: 'Branch manager', hint: 'Approve requests and check late items' },
      StoreKeeper: { title: 'Store keeper', hint: 'Give out, take back, and check stock' },
      Staff: { title: 'Staff member', hint: 'Borrowed items and supply requests' },
      'OrganizationAdmin (Tenant 2)': { title: 'Second organization', hint: 'Separate organization view' },
    } as Record<string, { title: string; hint: string }>,
  },

  home: {
    title: 'Home',
    loading: 'Loading your home screen...',
    loadError: 'Could not load your home screen. Refresh the page or ask your manager.',
    showingForPrefix: 'Showing items for:',
    allBranches: 'All branches',
    subtitlesByRole: {
      PlatformAdmin: 'Manage the organizations using this system.',
      OrganizationAdmin: 'Set up your branches, people, items, and labels.',
      UnitManager: 'Review requests waiting for approval and check late or low items.',
      StoreKeeper: 'Give out or take back equipment and watch store room stock.',
      Staff: 'See items you have borrowed and check your requests.',
    } as Record<string, string>,
    sectionAttentionTitle: 'What needs your attention',
    sectionAttentionEmpty: 'Everything is up to date. Nothing needs your attention right now.',
    staff: {
      borrowedTitle: 'Items you have borrowed',
      borrowedEmpty: 'Nothing borrowed right now. When you borrow an item it will show here.',
      requestsTitle: 'Your requests',
      requestsEmpty: 'You have not sent any requests yet.',
      primaryButton: 'Request items',
    },
    storeKeeper: {
      giveOutButton: 'Give out item',
      takeBackButton: 'Take back item',
      dueTodayOrLateTitle: 'Due back or late items',
      runningLowTitle: 'Running low in your store rooms',
      requestMoreButton: 'Request more',
      deliveriesTitle: 'Deliveries to confirm',
    },
    manager: {
      approvalsTitle: 'Requests waiting for your approval',
      lateTitle: 'Late items in your branches',
      lowTitle: 'Running low in your branches',
    },
    orgAdmin: {
      checklistTitle: 'Set up checklist',
      checklistSteps: {
        branches: 'Add branches and store rooms',
        people: 'Add people to your branches',
        items: 'Add items and suppliers',
        labels: 'Create barcode or QR labels',
      },
      quickLinksTitle: 'Quick tasks',
      addPersonButton: 'Add person',
      addItemButton: 'Add item',
      printLabelsButton: 'Print labels',
    },
    platformAdmin: {
      orgsTitle: 'Organizations',
      addOrgButton: 'Add organization',
    },
    categories: {
      tenant: 'Organization',
      approval: 'Needs approval',
      lateLoan: 'Late item',
      activeLoan: 'Borrowed item',
      lowStock: 'Running low',
      maintenance: 'Repair or service',
      alert: 'Alert',
      audit: 'Activity',
    },
  },

  organization: {
    eyebrow: 'Organization setup',
    title: 'Branches and store rooms',
    description: 'See how your branches, departments, and store rooms are organized.',
    loadError: 'Could not load branches and store rooms. Refresh the page or ask your manager.',
    treeTitle: 'Branches and departments',
    treeSubtitle: 'Managers can see their own branch and all departments under it.',
    locationsTitle: 'Store rooms and places',
    storeRoomBadge: 'Store room',
    orgsTitle: 'Your organizations',
    activeStatus: 'Active',
    inactiveStatus: 'Paused',
    addBranchTitle: 'Add a branch or department',
    addBranchSubtitle: 'Place it under an existing office or branch.',
    parentLabel: 'Belongs under',
    parentRootOption: 'Top level (head office)',
    nameLabel: 'Name',
    namePlaceholder: 'Chitwan Branch',
    codeLabel: 'Short code',
    codePlaceholder: 'BR-CHT',
    typeLabel: 'Level type',
    saveButton: 'Save branch',
    savingButton: 'Saving...',
    createError: 'Could not save that branch. Check the short code is not already used and try again.',
    emptyUnits: 'No branches added yet. Use the form to add your first head office or branch.',
    emptyLocations: 'No store rooms or places added yet.',
  },

  catalog: {
    eyebrow: 'Items and suppliers',
    title: 'Items and suppliers',
    description: 'Things your organization uses up or lends out, and suppliers where you buy them.',
    loadError: 'Could not load the item list. Refresh the page or ask your manager.',
    filterAll: 'All items',
    filterConsumable: 'Used-up items',
    filterReusable: 'Items you take back',
    itemsTitle: 'All items',
    colCode: 'Item code',
    colName: 'Item name',
    colType: 'Type',
    colWarnBelow: 'Warn me when below',
    suppliersTitle: 'Suppliers',
    suppliersSubtitle: 'Where we buy from',
    emptyItems: 'No items in this list yet. Add items so branches can track and request them.',
    emptySuppliers: 'No suppliers added yet.',
  },

  barcode: {
    eyebrow: 'Scan and labels',
    title: 'Scan a label or look up a tag',
    description: 'Point your camera at a label or type a tag number to see what it is.',
    loadError: 'Could not load labels. Refresh the page or ask your manager.',
    lookupTitle: 'Look up a label',
    lookupSubtitle: 'Point the camera at the label, or type the tag number.',
    cameraHelp: 'Point the camera at the label.',
    typeInsteadLink: 'Type the tag number instead',
    useCameraLink: 'Use camera instead',
    cameraBlockedError:
      'Camera access is turned off. Allow camera access in your browser, or type the tag number instead.',
    inputPlaceholder: 'Type the tag number here',
    findButton: 'Find item',
    notFoundError: 'That label is not in the system. Check the tag number or ask your manager.',
    resultPrefix: 'This label is for:',
    alreadyBorrowedMessage: 'This item is already borrowed. Take it back before giving it out again.',
    notAvailableMessage: 'This item cannot be given out right now because of its current state.',
    giveOutButton: 'Give to someone',
    takeBackButton: 'Take back item',
    labelsListTitle: 'Labels created',
    labelTypePrefix: 'For:',
    emptyLabels: 'No labels created yet. Create labels for your items, staff cards, and store rooms.',
  },

  stock: {
    eyebrow: 'Quantity in stock',
    title: 'Quantity in stock and history',
    description: 'See how much is in each store room and every change made to it.',
    loadError: 'Could not load quantities in stock. Refresh the page or ask your manager.',
    balancesTitle: 'Quantity in stock by store room',
    colItemAndPlace: 'Item and store room',
    colInStore: 'In store room',
    colSetAside: 'Set aside',
    colReady: 'Ready to use',
    historyTitle: 'Stock history',
    historySubtitle: 'Every time items came in or went out',
    emptyBalances: 'No stock recorded yet. Items received into a store room will show here.',
    emptyHistory: 'No stock changes recorded yet.',
  },

  assets: {
    eyebrow: 'Items you take back',
    title: 'Items you take back and repairs',
    description: 'Equipment tracked one by one, including condition and repairs.',
    loadError: 'Could not load equipment list. Refresh the page or ask your manager.',
    listTitle: 'All tracked equipment',
    colTag: 'Tag number',
    colSerial: 'Serial number',
    colPlace: 'Store room or place',
    colStatus: 'Status',
    colCondition: 'Condition',
    colCost: 'Cost',
    emptyAssets: 'No equipment added yet. Add laptops, projectors, or tools to track them by tag number.',
  },

  loans: {
    eyebrow: 'Borrowed items',
    title: 'Borrowed items',
    unitSubtitle: 'Equipment currently borrowed in your branches.',
    selfSubtitle: 'Items you have borrowed and when they are due back.',
    listTitle: 'Currently borrowed',
    listSubtitle: 'Each item can only be borrowed by one person at a time.',
    loadError: 'Could not load borrowed items. Refresh the page or ask your manager.',
    emptyLoans: 'Nothing borrowed right now. When you borrow an item it will show here.',
    personBorrowingLabel: 'Person borrowing:',
    conditionOutLabel: 'Condition when given out:',
    givenOutOnLabel: 'Given out:',
  },

  requests: {
    eyebrow: 'Requests for items',
    title: 'Requests for items',
    description: 'Ask an office above for supplies, or approve requests from your branches.',
    loadError: 'Could not load requests. Refresh the page or ask your manager.',
    listTitle: 'Requests',
    fromToConnector: 'to',
    approveButton: 'Approve request',
    escalateButton: 'Send to office above',
    rejectButton: 'Reject request',
    newRequestTitle: 'Request items',
    newRequestSubtitle: 'Your request goes to the office above your branch.',
    itemLabel: 'Item needed',
    priorityLabel: 'How urgent',
    qtyLabel: 'Amount needed',
    reasonLabel: 'Why you need this',
    reasonPlaceholder: 'Example: We need more A4 paper for front desk printing.',
    sendButton: 'Send request',
    sendingButton: 'Sending request...',
    ownApprovalError: 'You cannot approve your own request. Ask your manager to review it.',
    actionErrorFallback: 'Could not update that request. Refresh and try again.',
    emptyRequests: 'No requests right now. Use the form to ask for items your branch needs.',
    confirmSent: 'Request sent to the office above.',
  },

  notifications: {
    eyebrow: 'Alerts and messages',
    title: 'Alerts and messages',
    description: 'Updates about your requests, late items, and messages from your team.',
    loadError: 'Could not load alerts and messages. Refresh the page or ask your manager.',
    alertsTitle: 'Your alerts',
    emptyAlerts: 'No alerts right now. Updates about your requests and borrowed items will show here.',
    markAsReadButton: 'Mark as read',
    readBadge: 'Read',
    messagesTitle: 'Messages',
    emptyMessages: 'No messages yet. Messages about a request will show here.',
    linkedRequestPrefix: 'Request',
  },

  audit: {
    eyebrow: 'Activity history',
    title: 'Activity history',
    description: 'A record of who signed in, changed branches, approved requests, or moved items.',
    loadError: 'Could not load activity history. Refresh the page or ask your manager.',
    listTitle: 'Recent activity',
    colWhen: 'When',
    colWhat: 'What happened',
    colAbout: 'What it was about',
    colWho: 'Who',
    colDetails: 'Details',
    emptyAudit: 'No activity recorded yet.',
  },
} as const;
